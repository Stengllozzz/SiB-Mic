package com.sibmic.app.service

import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.update

/** Состояние работы микрофона, общее для сервиса и UI. */
data class MicState(
    val running: Boolean = false,
    val sending: Boolean = false,
    val peer: String? = null,
    val port: Int = 5000,
    val error: String? = null,
)

/**
 * Мост между foreground-сервисом и Compose UI.
 * Сервис пишет, экран читает через StateFlow.
 */
object MicStateHolder {

    private val _state = MutableStateFlow(MicState())
    val state: StateFlow<MicState> = _state.asStateFlow()

    fun update(block: (MicState) -> MicState) {
        _state.update(block)
    }

    fun reset(port: Int = _state.value.port) {
        // Ошибка сохраняется, чтобы пользователь увидел причину остановки.
        _state.update {
            it.copy(running = false, sending = false, peer = null, port = port)
        }
    }

    fun fail(message: String, port: Int) {
        _state.value = MicState(running = false, sending = false, peer = null, port = port, error = message)
    }
}
