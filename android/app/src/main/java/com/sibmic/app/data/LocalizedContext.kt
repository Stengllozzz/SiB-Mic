package com.sibmic.app.data

import android.content.Context
import android.content.res.Configuration
import java.util.Locale

/**
 * Обёртка Context без AppCompat: выбирает локаль по настройке языка.
 * null в настройках означает автоопределение по языку ОС (ru → русский, остальные → английский).
 */
object LocalizedContext {

    fun getContext(context: Context, language: String? = null): Context {
        val pref = language ?: SettingsRepository(context).language
        val code = resolveLanguage(pref)
        val config = Configuration(context.resources.configuration)
        config.setLocale(Locale(code))
        return context.createConfigurationContext(config)
    }

    fun resolveLanguage(language: String?): String = when (language) {
        SettingsRepository.LANG_RU -> SettingsRepository.LANG_RU
        SettingsRepository.LANG_EN -> SettingsRepository.LANG_EN
        else -> if (Locale.getDefault().language == "ru") {
            SettingsRepository.LANG_RU
        } else {
            SettingsRepository.LANG_EN
        }
    }
}
