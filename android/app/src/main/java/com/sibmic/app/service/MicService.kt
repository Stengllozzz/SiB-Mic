package com.sibmic.app.service

import android.Manifest
import android.app.Notification
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.app.Service
import android.content.Context
import android.content.Intent
import android.content.pm.PackageManager
import android.content.pm.ServiceInfo
import android.net.wifi.WifiManager
import android.os.IBinder
import android.os.PowerManager
import androidx.core.app.NotificationCompat
import androidx.core.app.ServiceCompat
import androidx.core.content.ContextCompat
import com.sibmic.app.MainActivity
import com.sibmic.app.R
import com.sibmic.app.audio.AudioCapturer
import com.sibmic.app.data.LogRepository
import com.sibmic.app.data.SettingsRepository
import com.sibmic.app.data.Transport
import com.sibmic.app.net.AudioTransport
import com.sibmic.app.net.TcpTransport
import com.sibmic.app.net.UdpTransport

/**
 * Foreground service: держит микрофон и сетевой сокет живыми при выключенном экране.
 * Вся работа — в [AudioCapturer] и выбранном транспорте ([UdpTransport] для Wi-Fi,
 * [TcpTransport] для USB через ADB); сервис только связывает их,
 * удерживает блокировки и показывает уведомление.
 */
class MicService : Service() {

    private var capturer: AudioCapturer? = null
    private var transport: AudioTransport? = null
    private var notificationManager: NotificationManager? = null

    // Не даём системе усыпить CPU и отключить Wi-Fi во время передачи.
    private var wakeLock: PowerManager.WakeLock? = null
    private var wifiLock: WifiManager.WifiLock? = null

    override fun onCreate() {
        super.onCreate()
        notificationManager = getSystemService(Context.NOTIFICATION_SERVICE) as NotificationManager
        createChannel()
    }

    override fun onBind(intent: Intent?): IBinder? = null

    override fun onStartCommand(intent: Intent?, flags: Int, startId: Int): Int {
        when (intent?.action) {
            ACTION_START -> {
                if (ContextCompat.checkSelfPermission(this, Manifest.permission.RECORD_AUDIO) !=
                    PackageManager.PERMISSION_GRANTED
                ) {
                    LogRepository.log("Нет разрешения на микрофон — запуск отменён")
                    MicStateHolder.fail("Нет разрешения на микрофон", SettingsRepository(this).port)
                    stopSelf()
                    return START_NOT_STICKY
                }

                startForegroundInternal("Подготовка микрофона…")
                startStreaming()
            }

            ACTION_STOP -> {
                LogRepository.log("Получена команда «Стоп»")
                stopStreaming(stopService = true)
            }

            else -> LogRepository.log("Сервис запущен без команды — игнорирую")
        }
        return START_NOT_STICKY
    }

    private fun startStreaming() {
        if (capturer != null || transport != null) return

        if (ContextCompat.checkSelfPermission(this, Manifest.permission.RECORD_AUDIO) !=
            PackageManager.PERMISSION_GRANTED
        ) {
            LogRepository.log("Нет разрешения на микрофон — запуск отменён")
            MicStateHolder.fail("Нет разрешения на микрофон", SettingsRepository(this).port)
            stopStreaming(stopService = true)
            return
        }

        val settings = SettingsRepository(this)
        val port = settings.port
        val transportKind = settings.transport
        MicStateHolder.update { MicState(running = true, port = port) }
        LogRepository.log("Запуск сервиса: ${transportKind.title}, порт $port")

        acquireLocks(useWifi = transportKind == Transport.WIFI)

        val transport: AudioTransport = when (transportKind) {
            Transport.USB -> TcpTransport(
                listenPort = port,
                log = { message -> LogRepository.log(message) },
                onPeerState = { peer, sending ->
                    MicStateHolder.update { it.copy(peer = peer, sending = sending) }
                    updateNotification(peer, sending)
                }
            )

            Transport.WIFI -> UdpTransport(
                listenPort = port,
                log = { message -> LogRepository.log(message) },
                onPeerState = { peer, sending ->
                    MicStateHolder.update { it.copy(peer = peer, sending = sending) }
                    updateNotification(peer, sending)
                }
            )
        }

        try {
            transport.start()
        } catch (e: Exception) {
            LogRepository.log(
                if (transportKind == Transport.USB) {
                    "Не удалось открыть TCP-порт $port: ${e.message}"
                } else {
                    "Не удалось открыть UDP-порт $port: ${e.message}"
                }
            )
            MicStateHolder.fail("Порт $port занят или недоступен", port)
            releaseLocks()
            stopForegroundCompat()
            stopSelf()
            return
        }
        this.transport = transport

        val capturer = AudioCapturer(
            log = { message -> LogRepository.log(message) },
            onFrame = { data, length -> transport.sendFrame(data, length) }
        )

        if (!capturer.start()) {
            transport.stop()
            this.transport = null
            MicStateHolder.fail("Микрофон недоступен", port)
            stopStreaming(stopService = true)
            return
        }
        this.capturer = capturer
        updateNotification(null, false)
    }

    private fun stopStreaming(stopService: Boolean) {
        capturer?.stop()
        capturer = null

        transport?.stop()
        transport = null

        releaseLocks()

        if (stopService) {
            LogRepository.log("Передача остановлена")
            MicStateHolder.reset(SettingsRepository(this).port)
            stopForegroundCompat()
            stopSelf()
        }
    }

    override fun onDestroy() {
        capturer?.stop()
        capturer = null
        transport?.stop()
        transport = null
        releaseLocks()
        if (MicStateHolder.state.value.running) {
            MicStateHolder.reset(SettingsRepository(this).port)
        }
        super.onDestroy()
    }

    /**
     * Блокировка CPU (PARTIAL_WAKE_LOCK) не даёт системе усыпить процесс,
     * когда экран телефона выключен. Wi-Fi lock удерживает радио активным,
     * чтобы пакеты не терялись в режиме энергосбережения.
     */
    private fun acquireLocks(useWifi: Boolean) {
        try {
            val power = getSystemService(Context.POWER_SERVICE) as PowerManager
            wakeLock = power.newWakeLock(PowerManager.PARTIAL_WAKE_LOCK, "SiBMic:stream").apply {
                setReferenceCounted(false)
                acquire()
            }
            LogRepository.log("WakeLock: CPU удерживается во время передачи")
        } catch (e: Exception) {
            LogRepository.log("Не удалось получить WakeLock: ${e.message}")
        }

        if (!useWifi) return

        try {
            val wifiManager = applicationContext.getSystemService(Context.WIFI_SERVICE) as WifiManager
            @Suppress("DEPRECATION")
            val lock = wifiManager.createWifiLock(WifiManager.WIFI_MODE_FULL_LOW_LATENCY, "SiBMic:wifi")
            lock.setReferenceCounted(false)
            lock.acquire()
            wifiLock = lock
            LogRepository.log("Wi-Fi lock: радио удерживается активным")
        } catch (e: Exception) {
            LogRepository.log("Не удалось получить Wi-Fi lock: ${e.message}")
        }
    }

    private fun releaseLocks() {
        wakeLock?.let { lock ->
            if (lock.isHeld) {
                runCatching { lock.release() }
            }
        }
        wakeLock = null

        wifiLock?.let { lock ->
            if (lock.isHeld) {
                runCatching { lock.release() }
            }
        }
        wifiLock = null
    }

    private fun createChannel() {
        val channel = NotificationChannel(
            CHANNEL_ID,
            getString(R.string.notification_channel_name),
            NotificationManager.IMPORTANCE_LOW
        ).apply {
            description = getString(R.string.notification_channel_description)
            setShowBadge(false)
        }
        notificationManager?.createNotificationChannel(channel)
    }

    private fun startForegroundInternal(text: String) {
        val notification = buildNotification(text)
        val type = if (android.os.Build.VERSION.SDK_INT >= android.os.Build.VERSION_CODES.R) {
            ServiceInfo.FOREGROUND_SERVICE_TYPE_MICROPHONE
        } else {
            0
        }
        ServiceCompat.startForeground(this, NOTIFICATION_ID, notification, type)
    }

    private fun updateNotification(peer: String?, sending: Boolean) {
        if (!MicStateHolder.state.value.running) return
        val text = when {
            sending && peer != null -> getString(R.string.notification_sending, peer)
            peer != null -> getString(R.string.notification_waiting, peer)
            else -> getString(R.string.notification_waiting_peer)
        }
        notificationManager?.notify(NOTIFICATION_ID, buildNotification(text))
    }

    private fun buildNotification(text: String): Notification {
        val openIntent = PendingIntent.getActivity(
            this,
            0,
            Intent(this, MainActivity::class.java),
            PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_IMMUTABLE
        )
        val stopIntent = PendingIntent.getService(
            this,
            1,
            Intent(this, MicService::class.java).setAction(ACTION_STOP),
            PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_IMMUTABLE
        )

        return NotificationCompat.Builder(this, CHANNEL_ID)
            .setSmallIcon(R.drawable.ic_stat_mic)
            .setContentTitle(getString(R.string.notification_title))
            .setContentText(text)
            .setContentIntent(openIntent)
            .setOngoing(true)
            .setOnlyAlertOnce(true)
            .setPriority(NotificationCompat.PRIORITY_LOW)
            .setCategory(NotificationCompat.CATEGORY_SERVICE)
            .addAction(0, getString(R.string.action_stop), stopIntent)
            .build()
    }

    private fun stopForegroundCompat() {
        ServiceCompat.stopForeground(this, ServiceCompat.STOP_FOREGROUND_REMOVE)
    }

    companion object {
        const val ACTION_START = "com.sibmic.app.action.START"
        const val ACTION_STOP = "com.sibmic.app.action.STOP"
        private const val CHANNEL_ID = "sibmic_mic"
        private const val NOTIFICATION_ID = 42

        fun start(context: Context) {
            val intent = Intent(context, MicService::class.java).setAction(ACTION_START)
            ContextCompat.startForegroundService(context, intent)
        }

        fun stop(context: Context) {
            val intent = Intent(context, MicService::class.java).setAction(ACTION_STOP)
            context.startService(intent)
        }
    }
}
