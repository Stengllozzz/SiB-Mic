package com.sibmic.app.audio

import android.annotation.SuppressLint
import android.media.AudioFormat
import android.media.AudioRecord
import android.media.MediaRecorder
import android.os.Process
import kotlin.math.max

/**
 * Захват микрофона: PCM 16-bit mono.
 * Читает кадры фиксированного размера ([frameSamples] сэмплов) и отдаёт их в [onFrame]
 * из собственного потока с приоритетом URGENT_AUDIO.
 */
class AudioCapturer(
    private val sampleRate: Int = 48_000,
    private val frameSamples: Int = 1024,
    private val log: (String) -> Unit,
    private val onFrame: (data: ByteArray, length: Int) -> Unit,
) {

    private val frameBytes = frameSamples * 2
    private var record: AudioRecord? = null
    private var thread: Thread? = null

    @Volatile
    private var running = false

    @SuppressLint("MissingPermission")
    fun start(): Boolean {
        if (running) return true

        val minBuffer = AudioRecord.getMinBufferSize(
            sampleRate,
            AudioFormat.CHANNEL_IN_MONO,
            AudioFormat.ENCODING_PCM_16BIT
        )
        if (minBuffer <= 0) {
            log("Ошибка аудио: не удалось определить размер буфера ($minBuffer)")
            return false
        }

        val bufferSize = max(minBuffer, frameBytes * 4)
        val recorder = try {
            AudioRecord(
                MediaRecorder.AudioSource.MIC,
                sampleRate,
                AudioFormat.CHANNEL_IN_MONO,
                AudioFormat.ENCODING_PCM_16BIT,
                bufferSize
            )
        } catch (e: SecurityException) {
            log("Нет разрешения на микрофон: ${e.message}")
            return false
        } catch (e: Exception) {
            log("Ошибка создания AudioRecord: ${e.message}")
            return false
        }

        if (recorder.state != AudioRecord.STATE_INITIALIZED) {
            recorder.release()
            log("AudioRecord не инициализирован (микрофон занят?)")
            return false
        }

        record = recorder
        running = true

        try {
            recorder.startRecording()
        } catch (e: Exception) {
            recorder.release()
            record = null
            running = false
            log("Не удалось запустить запись: ${e.message}")
            return false
        }

        thread = Thread({ captureLoop(recorder) }, "SiBMic-Audio").apply {
            priority = Thread.MAX_PRIORITY
            start()
        }
        log("Захват микрофона запущен: ${sampleRate} Гц, mono, 16 бит, кадр ${frameSamples} сэмплов")
        return true
    }

    private fun captureLoop(recorder: AudioRecord) {
        Process.setThreadPriority(Process.THREAD_PRIORITY_URGENT_AUDIO)
        val frame = ByteArray(frameBytes)

        while (running) {
            var filled = 0
            while (filled < frameBytes && running) {
                val read = try {
                    recorder.read(frame, filled, frameBytes - filled)
                } catch (e: Exception) {
                    log("Ошибка чтения аудио: ${e.message}")
                    -1
                }
                if (read <= 0) {
                    if (read < 0) {
                        log("AudioRecord вернул ошибку $read — захват остановлен")
                        running = false
                    }
                    break
                }
                filled += read
            }

            if (filled == frameBytes && running) {
                try {
                    onFrame(frame, filled)
                } catch (e: Exception) {
                    log("Ошибка отправки кадра: ${e.message}")
                }
            }
        }
    }

    fun stop() {
        running = false
        thread?.join(700)
        thread = null

        record?.let { recorder ->
            try {
                if (recorder.recordingState == AudioRecord.RECORDSTATE_RECORDING) {
                    recorder.stop()
                }
            } catch (_: Exception) {
                // Игнорируем: останавливаемся в любом случае.
            }
            recorder.release()
        }
        record = null
        log("Захват микрофона остановлен")
    }
}
