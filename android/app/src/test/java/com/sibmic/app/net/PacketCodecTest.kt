package com.sibmic.app.net

import org.junit.Assert.assertEquals
import org.junit.Assert.assertThrows
import org.junit.Test
import java.nio.ByteBuffer
import java.nio.ByteOrder

/**
 * Проверяет, что Android-отправитель формирует ровно тот заголовок,
 * который разбирает ПК-клиент SiB-Mic.
 */
class PacketCodecTest {

    @Test
    fun headerMatchesPcClientLayout() {
        val pcm = ByteArray(960) { (it % 256).toByte() }
        val target = ByteArray(PacketCodec.HEADER_SIZE + pcm.size)

        val total = PacketCodec.encode(
            sequence = 7,
            timestampUs = 1_700_000_000_123_456L,
            pcm = pcm,
            length = pcm.size,
            target = target
        )

        assertEquals(979, total)

        val buffer = ByteBuffer.wrap(target).order(ByteOrder.LITTLE_ENDIAN)
        val magic = ByteArray(4).also { buffer.get(it) }
        assertEquals("SIBM", String(magic, Charsets.US_ASCII))
        assertEquals(1, buffer.get().toInt())
        assertEquals(7, buffer.int)
        assertEquals(1_700_000_000_123_456L, buffer.long)
        assertEquals(960, buffer.short.toInt() and 0xFFFF)

        // PCM идёт сразу после 19-байтного заголовка.
        assertEquals(pcm[0], target[19])
        assertEquals(pcm[959], target[978])
    }

    @Test
    fun sequenceUsesFullUint32Range() {
        val target = ByteArray(PacketCodec.HEADER_SIZE + 2)
        PacketCodec.encode(-1, 0, ByteArray(2), 2, target)

        val buffer = ByteBuffer.wrap(target).order(ByteOrder.LITTLE_ENDIAN)
        buffer.position(5)
        assertEquals(0xFFFFFFFFL, buffer.int.toLong() and 0xFFFFFFFFL)
    }

    @Test
    fun rejectsEmptyAndOversizedPayload() {
        val target = ByteArray(PacketCodec.HEADER_SIZE + 16)
        assertThrows(IllegalArgumentException::class.java) {
            PacketCodec.encode(1, 0, ByteArray(16), 0, target)
        }
        assertThrows(IllegalArgumentException::class.java) {
            PacketCodec.encode(1, 0, ByteArray(16), PacketCodec.MAX_PAYLOAD + 2, target)
        }
    }
}
