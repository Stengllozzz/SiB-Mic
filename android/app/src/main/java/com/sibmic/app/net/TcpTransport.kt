package com.sibmic.app.net

import android.content.Context
import android.os.SystemClock
import android.util.Log
import com.sibmic.app.R
import com.sibmic.app.data.LocalizedContext
import java.net.InetSocketAddress
import java.net.ServerSocket
import java.net.Socket
import java.net.SocketTimeoutException

/**
 * Приём соединения по TCP для USB-режима через ADB.
 *
 * На ПК выполняется `adb forward tcp:<порт> tcp:<порт>`, поэтому ПК подключается
 * к 127.0.0.1:<порт>, а ADB проксирует соединение на этот сервер в телефоне.
 * USB-тетеринг и IP-адреса не нужны.
 *
 * Телефон — сервер. После подключения ПК присылает PING (любые байты), телефон
 * запоминает, что канал жив, и начинает писать в сокет обычные пакеты SiB-Mic.
 * Если данные от ПК не приходят дольше [PEER_TIMEOUT_MS], передача ставится
 * на паузу, но TCP-соединение и сервер продолжают работать.
 */
class TcpTransport(
    private val context: Context,
    private val listenPort: Int,
    private val log: (String) -> Unit,
    private val onPeerState: (peer: String?, sending: Boolean) -> Unit,
) : AudioTransport {

    private var serverSocket: ServerSocket? = null
    private var client: Socket? = null
    private var acceptThread: Thread? = null
    private var readThread: Thread? = null

    @Volatile
    private var running = false

    @Volatile
    private var sending = false

    @Volatile
    private var lastPeerPacketAt = 0L

    private val writeLock = Any()
    private var sequence = 1
    private val packetBuffer = ByteArray(PacketCodec.HEADER_SIZE + PacketCodec.MAX_PAYLOAD)

    private fun s(id: Int, vararg args: Any): String =
        LocalizedContext.getContext(context).getString(id, *args)

    override fun start() {
        if (running) return

        val server = try {
            ServerSocket().apply {
                reuseAddress = true
                bind(InetSocketAddress(listenPort))
                soTimeout = 500
            }
        } catch (e: Exception) {
            Log.e("SiBMic", s(R.string.log_tcp_port_busy, listenPort), e)
            throw e
        }

        serverSocket = server
        running = true
        acceptThread = Thread({ acceptLoop(server) }, "SiBMic-TcpAccept").apply {
            priority = Thread.NORM_PRIORITY + 1
            start()
        }

        log(s(R.string.log_tcp_server_open, listenPort))
    }

    override fun sendFrame(pcm: ByteArray, length: Int) {
        if (!running || !sending) return
        if (length <= 0 || length > PacketCodec.MAX_PAYLOAD) return

        val socket = client ?: return
        val timestampUs = System.currentTimeMillis() * 1000

        synchronized(writeLock) {
            if (!sending || client !== socket) return

            val total = PacketCodec.encode(sequence, timestampUs, pcm, length, packetBuffer)
            sequence++

            try {
                socket.getOutputStream().write(packetBuffer, 0, total)
                socket.getOutputStream().flush()
            } catch (e: Exception) {
                log(s(R.string.log_tcp_send_error, e.message.orEmpty()))
                // Закрываем сокет, чтобы read-поток сразу завершил соединение.
                runCatching { socket.close() }
            }
        }
    }

    override fun stop() {
        if (!running) return
        running = false
        sending = false

        val server = serverSocket
        val socket = client
        serverSocket = null
        client = null

        runCatching { server?.close() }
        runCatching { socket?.close() }
        runCatching { acceptThread?.join(700) }
        runCatching { readThread?.join(700) }

        acceptThread = null
        readThread = null

        log(s(R.string.log_tcp_server_closed))
        onPeerState(null, false)
    }

    private fun acceptLoop(server: ServerSocket) {
        while (running) {
            val socket = try {
                server.accept()
            } catch (_: SocketTimeoutException) {
                continue
            } catch (e: Exception) {
                if (running) {
                    log(s(R.string.log_tcp_accept_error, e.message.orEmpty()))
                    SystemClock.sleep(300)
                }
                continue
            }

            serveClient(socket)
        }
    }

    /** Обслуживает одно подключение ПК, затем возвращается к ожиданию нового. */
    private fun serveClient(socket: Socket) {
        try {
            socket.tcpNoDelay = true
            socket.sendBufferSize = 256 * 1024
            socket.soTimeout = 500
        } catch (e: Exception) {
            log(s(R.string.log_tcp_socket_config_failed, e.message.orEmpty()))
        }

        client = socket
        sending = false
        lastPeerPacketAt = SystemClock.elapsedRealtime()
        log(s(R.string.log_pc_connected_tcp, socket.inetAddress?.hostAddress ?: "127.0.0.1"))

        val thread = Thread({ readLoop(socket) }, "SiBMic-TcpRead").apply {
            priority = Thread.NORM_PRIORITY + 1
            start()
        }
        readThread = thread

        // Ждём завершения соединения в этом же потоке, чтобы не принимать
        // второе подключение поверх активного.
        runCatching { thread.join() }
    }

    private fun readLoop(socket: Socket) {
        val buffer = ByteArray(512)

        try {
            while (running && client === socket && !socket.isClosed) {
                val read = try {
                    socket.getInputStream().read(buffer)
                } catch (_: SocketTimeoutException) {
                    checkPeerLiveness()
                    continue
                }

                if (read <= 0) break

                lastPeerPacketAt = SystemClock.elapsedRealtime()
                if (!sending) {
                    sending = true
                    onPeerState(PEER_LABEL, true)
                    log(s(R.string.log_tcp_ping_received))
                }
            }
        } catch (e: Exception) {
            if (running && !socket.isClosed) {
                log(s(R.string.log_tcp_receive_error, e.message.orEmpty()))
            }
        } finally {
            synchronized(writeLock) {
                sending = false
                if (client === socket) {
                    client = null
                }
            }

            runCatching { socket.close() }
            onPeerState(null, false)
            log(s(R.string.log_tcp_connection_closed))
        }
    }

    private fun checkPeerLiveness() {
        if (!sending) return
        if (SystemClock.elapsedRealtime() - lastPeerPacketAt <= PEER_TIMEOUT_MS) return

        sending = false
        onPeerState(PEER_LABEL, false)
        log(s(R.string.log_tcp_timeout, (PEER_TIMEOUT_MS / 1000).toInt()))
    }

    companion object {
        private const val PEER_TIMEOUT_MS = 8_000L
        private const val PEER_LABEL = "USB (ADB)"
    }
}
