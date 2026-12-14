package com.sibmic.app.net

/**
 * Общий интерфейс транспорта звука.
 *
 * Wi-Fi использует UDP ([UdpTransport]), USB-режим через ADB — TCP ([TcpTransport]).
 * Формат пакетов одинаковый: заголовок SiB Mic + PCM 16-bit mono.
 */
interface AudioTransport {

    /** Открывает сокет. Бросает исключение, если порт занят или недоступен. */
    fun start()

    /** Закрывает сокет и останавливает фоновые потоки. */
    fun stop()

    /** Кодирует и отправляет один кадр PCM. Вызывается из аудиопотока. */
    fun sendFrame(pcm: ByteArray, length: Int)
}
