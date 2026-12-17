package com.sibmic.app.net

import java.nio.ByteBuffer
import java.nio.ByteOrder

/**
 * Формат пакета SiB-Mic (совместим с ПК-клиентом):
 *
 * | смещение | размер | поле                                  |
 * |---------:|-------:|---------------------------------------|
 * | 0        | 4      | magic "SIBM"                          |
 * | 4        | 1      | версия = 1                            |
 * | 5        | 4      | sequence (uint32, little-endian)      |
 * | 9        | 8      | timestamp, микросекунды (uint64)      |
 * | 17       | 2      | длина PCM в байтах (uint16)           |
 * | 19       | N      | PCM 16-bit signed mono, little-endian |
 */
object PacketCodec {

    const val HEADER_SIZE = 19
    const val MAGIC_VERSION_BYTE = 1
    private val MAGIC = byteArrayOf(0x53, 0x49, 0x42, 0x4D) // "SIBM"

    /** Максимальный payload, который принимает ПК-клиент. */
    const val MAX_PAYLOAD = 8192

    /**
     * Пишет заголовок и PCM в [target]. Возвращает длину готовой датаграммы.
     * [target] должен быть не меньше HEADER_SIZE + length.
     */
    fun encode(sequence: Int, timestampUs: Long, pcm: ByteArray, length: Int, target: ByteArray): Int {
        require(length > 0 && length <= MAX_PAYLOAD) { "Invalid PCM length: $length" }
        require(target.size >= HEADER_SIZE + length) { "Buffer smaller than packet" }

        val buffer = ByteBuffer.wrap(target).order(ByteOrder.LITTLE_ENDIAN)
        buffer.put(MAGIC)
        buffer.put(MAGIC_VERSION_BYTE.toByte())
        buffer.putInt(sequence)
        buffer.putLong(timestampUs)
        buffer.putShort(length.toShort())
        buffer.put(pcm, 0, length)
        return HEADER_SIZE + length
    }
}
