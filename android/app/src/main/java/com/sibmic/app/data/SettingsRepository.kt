package com.sibmic.app.data

import android.content.Context
import android.content.SharedPreferences

/**
 * Единственный источник настроек (SharedPreferences).
 * Хранит порт, выбранный сетевой интерфейс и язык (null = авто).
 */
class SettingsRepository(context: Context) {

    private val prefs: SharedPreferences =
        context.applicationContext.getSharedPreferences(PREFS_NAME, Context.MODE_PRIVATE)

    var port: Int
        get() = prefs.getInt(KEY_PORT, DEFAULT_PORT).coerceIn(1, 65535)
        set(value) {
            prefs.edit().putInt(KEY_PORT, value.coerceIn(1, 65535)).apply()
        }

    var transport: Transport
        get() = when (prefs.getString(KEY_TRANSPORT, Transport.WIFI.name)) {
            Transport.USB.name -> Transport.USB
            else -> Transport.WIFI
        }
        set(value) {
            prefs.edit().putString(KEY_TRANSPORT, value.name).apply()
        }

    var permissionsIntroShown: Boolean
        get() = prefs.getBoolean(KEY_INTRO, false)
        set(value) {
            prefs.edit().putBoolean(KEY_INTRO, value).apply()
        }

    // null — автоопределение по языку ОС, иначе "ru" или "en".
    var language: String?
        get() = prefs.getString(KEY_LANGUAGE, null)?.takeIf { it == LANG_RU || it == LANG_EN }
        set(value) {
            val normalized = value?.takeIf { it == LANG_RU || it == LANG_EN }
            prefs.edit().putString(KEY_LANGUAGE, normalized).apply()
        }

    val effectiveLanguage: String
        get() = LocalizedContext.resolveLanguage(language)

    companion object {
        const val DEFAULT_PORT = 5000
        const val LANG_RU = "ru"
        const val LANG_EN = "en"
        private const val PREFS_NAME = "sibmic_settings"
        private const val KEY_PORT = "port"
        private const val KEY_TRANSPORT = "transport"
        private const val KEY_INTRO = "permissions_intro_shown"
        private const val KEY_LANGUAGE = "language"
    }
}
