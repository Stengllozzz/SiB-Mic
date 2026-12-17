package com.sibmic.app.net

import android.content.Context
import android.os.SystemClock
import android.util.Log
import com.sibmic.app.R
import com.sibmic.app.data.LocalizedContext
import java.net.DatagramPacket
import java.net.DatagramSocket
import java.net.InetSocketAddress
import java.net.SocketTimeoutException

/**
 * Сетевой слой приложения-отправителя.
 *
 * Приложение НЕ принимает аудио. Оно слушает UDP-порт и ждёт первый пакет от ПК
 * (рукопожатие: ПК присылает "START" или любой другой пакет). Адрес отправителя
 * запоминается, после чего на него непрерывно уходят пакеты с микрофоном.
 * Если ПК молчит дольше [PEER_TIMEOUT_MS], передача ставится на паузу,
 * но сокет продолжает слушать — можно переподключиться.
 */
class UdpTransport(
    private val context: Context,
    private val listenPort: Int,
    private val log: (String) -> Unit,
    private val onPeerState: (peer: String?, sending: Boolean) -> Unit,
) : AudioTransport {

    private var listenSocket: DatagramSocket? = null
    private var sendSocket: DatagramSocket? = null
    private var receiveThread: Thread? = null

    @Volatile
    private var running = false

    @Volatile
    private var peer: InetSocketAddress? = null

    @Volatile
    private var sending = false

    @Volatile
    private var lastPeerPacketAt = 0L

    @Volatile
    private var lastSendErrorAt = 0L

    private var sequence = 1
    private val packetBuffer = ByteArray(PacketCodec.HEADER_SIZE + PacketCodec.MAX_PAYLOAD)

    private fun s(id: Int, vararg args: Any): String =
        LocalizedContext.getContext(context).getString(id, *args)

    /** Открывает сокет. Бросает исключение, если порт занят или недоступен. */
    override fun start() {
        if (running) return

        val receiver = try {
            DatagramSocket(null).apply {
                reuseAddress = true
                bind(InetSocketAddress(listenPort))
                soTimeout = 500
            }
        } catch (e: Exception) {
            Log.e("SiBMic", s(R.string.log_udp_port_busy, listenPort), e)
            throw e
        }
        listenSocket = receiver
        sendSocket = DatagramSocket()

        running = true
        receiveThread = Thread({ receiveLoop(receiver) }, "SiBMic-Udp").apply {
            priority = Thread.NORM_PRIORITY + 1
            start()
        }

        log(s(R.string.log_udp_socket_open, listenPort))
    }

    private fun receiveLoop(socket: DatagramSocket) {
        val buffer = ByteArray(1500)

        while (running) {
            try {
                val packet = DatagramPacket(buffer, buffer.size)
                socket.receive(packet)
                handlePeerPacket(packet)
            } catch (_: SocketTimeoutException) {
                checkPeerLiveness()
                continue
            } catch (e: Exception) {
                if (running) {
                    log(s(R.string.log_udp_receive_error, e.message.orEmpty()))
                    SystemClock.sleep(200)
                }
            }
        }
    }

    private fun handlePeerPacket(packet: DatagramPacket) {
        val address = packet.socketAddress as? InetSocketAddress ?: return
        val now = SystemClock.elapsedRealtime()
        lastPeerPacketAt = now

        val previous = peer
        val changed = previous == null ||
            previous.address != address.address ||
            previous.port != address.port

        peer = address

        if (changed) {
            log(s(R.string.log_pc_found, format(address)))
        }

        val wasSending = sending
        if (!wasSending) {
            sending = true
            log(s(R.string.log_packet_received))
        }

        if (changed || !wasSending) {
            onPeerState(format(address), true)
        }
    }

    private fun checkPeerLiveness() {
        if (!sending) return
        if (SystemClock.elapsedRealtime() - lastPeerPacketAt <= PEER_TIMEOUT_MS) return

        sending = false
        onPeerState(peer?.let { format(it) }, false)
        log(s(R.string.log_udp_timeout, (PEER_TIMEOUT_MS / 1000).toInt()))
    }

    /** Кодирует и отправляет один кадр PCM. Вызывается из аудиопотока. */
    override fun sendFrame(pcm: ByteArray, length: Int) {
        if (!running || !sending) return
        if (length <= 0 || length > PacketCodec.MAX_PAYLOAD) return

        val target = peer ?: return
        val socket = sendSocket ?: return

        val timestampUs = System.currentTimeMillis() * 1000
        val total = PacketCodec.encode(sequence, timestampUs, pcm, length, packetBuffer)
        sequence++

        try {
            socket.send(DatagramPacket(packetBuffer, total, target))
        } catch (e: Exception) {
            val now = SystemClock.elapsedRealtime()
            if (now - lastSendErrorAt > 3000) {
                lastSendErrorAt = now
                log(s(R.string.log_udp_send_error, e.message.orEmpty()))
            }
        }
    }

    override fun stop() {
        if (!running) return
        running = false
        sending = false

        runCatching { listenSocket?.close() }
        runCatching { sendSocket?.close() }
        runCatching { receiveThread?.join(700) }

        listenSocket = null
        sendSocket = null
        receiveThread = null
        peer = null

        log(s(R.string.log_udp_socket_closed))
        onPeerState(null, false)
    }

    private fun format(address: InetSocketAddress): String =
        "${address.address?.hostAddress ?: "?"}:${address.port}"

    companion object {
        private const val PEER_TIMEOUT_MS = 8_000L
    }
}
