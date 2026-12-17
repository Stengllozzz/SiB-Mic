package com.sibmic.app.data

import android.util.Log
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.update
import java.text.SimpleDateFormat
import java.util.Date
import java.util.Locale

/** Одна строка журнала: время + текст. */
data class LogLine(val time: String, val text: String)

/**
 * Журнал приложения. Живёт в памяти процесса: экран логов видит те же события,
 * что и сервис. Хранится последние [MAX_LINES] записей.
 */
object LogRepository {

    private const val MAX_LINES = 500
    private const val TAG = "SiBMic"

    private val timeFormat = SimpleDateFormat("HH:mm:ss", Locale.getDefault())

    private val _lines = MutableStateFlow<List<LogLine>>(emptyList())
    val lines: StateFlow<List<LogLine>> = _lines.asStateFlow()

    fun log(text: String) {
        Log.i(TAG, text)
        val stamp = synchronized(timeFormat) { timeFormat.format(Date()) }
        _lines.update { current ->
            val next = current + LogLine(stamp, text)
            if (next.size > MAX_LINES) next.subList(next.size - MAX_LINES, next.size).toList() else next
        }
    }

    fun clear(message: String) {
        _lines.value = emptyList()
        log(message)
    }
}
