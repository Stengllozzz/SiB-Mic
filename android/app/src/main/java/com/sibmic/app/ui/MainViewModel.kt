package com.sibmic.app.ui

import android.app.Application
import androidx.lifecycle.AndroidViewModel
import androidx.lifecycle.viewModelScope
import com.sibmic.app.data.LogRepository
import com.sibmic.app.data.SettingsRepository
import com.sibmic.app.data.Transport
import com.sibmic.app.net.IpProvider
import com.sibmic.app.net.IpResult
import com.sibmic.app.service.MicService
import com.sibmic.app.service.MicStateHolder
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.isActive
import kotlinx.coroutines.launch

/**
 * Состояние главного экрана и команды сервису.
 * IP пересчитывается при смене интерфейса и раз в 2 секунды, пока передача выключена.
 */
class MainViewModel(application: Application) : AndroidViewModel(application) {

    private val settings = SettingsRepository(application)

    private val _port = MutableStateFlow(settings.port)
    val port: StateFlow<Int> = _port.asStateFlow()

    private val _transport = MutableStateFlow(settings.transport)
    val transport: StateFlow<Transport> = _transport.asStateFlow()

    private val _ip = MutableStateFlow<IpResult?>(null)
    val ip: StateFlow<IpResult?> = _ip.asStateFlow()

    val micState = MicStateHolder.state
    val logs = LogRepository.lines

    init {
        refreshIp()
        viewModelScope.launch {
            while (isActive) {
                delay(2_000)
                if (!micState.value.running) {
                    refreshIp()
                }
            }
        }
    }

    fun refreshIp() {
        viewModelScope.launch(Dispatchers.IO) {
            _ip.value = IpProvider.resolve(getApplication(), _transport.value)
        }
    }

    fun setTransport(value: Transport) {
        if (_transport.value == value) return
        if (micState.value.running) {
            LogRepository.log("Смена интерфейса недоступна во время передачи — сначала «Стоп»")
            return
        }
        _transport.value = value
        settings.transport = value
        LogRepository.log("Интерфейс: ${value.title}")
        refreshIp()
    }

    fun setPort(value: Int) {
        if (micState.value.running) {
            LogRepository.log("Смена порта недоступна во время передачи — сначала «Стоп»")
            return
        }
        val clamped = value.coerceIn(1, 65535)
        _port.value = clamped
        settings.port = clamped
        LogRepository.log("Порт изменён на $clamped (применится при следующем старте)")
    }

    fun start() {
        val state = micState.value
        if (state.running) return

        val context = getApplication<Application>()
        val permission = android.Manifest.permission.RECORD_AUDIO
        if (androidx.core.content.ContextCompat.checkSelfPermission(context, permission) !=
            android.content.pm.PackageManager.PERMISSION_GRANTED
        ) {
            LogRepository.log("Старт отменён: нет разрешения на микрофон")
            return
        }

        LogRepository.log(
            "Старт: ${_transport.value.title}, порт ${_port.value}, IP ${_ip.value?.address ?: "не определён"}"
        )
        MicService.start(context)
    }

    fun stop() {
        MicService.stop(getApplication())
    }

    fun clearLogs() {
        LogRepository.clear()
    }
}
