package com.sibmic.app.data

import android.content.Context
import android.content.res.Configuration
import android.content.res.Resources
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

    fun resolveLanguage(language: String?): String {
        val normalized = language?.trim()?.lowercase()
        if (normalized == SettingsRepository.LANG_RU) return SettingsRepository.LANG_RU
        if (normalized == SettingsRepository.LANG_EN) return SettingsRepository.LANG_EN

        // Язык ещё не выбран: берём язык системы, не зависит от обёрнутого контекста.
        val systemLanguage = Resources.getSystem().configuration.locales[0].language
        return if (systemLanguage.startsWith(SettingsRepository.LANG_RU, ignoreCase = true)) {
            SettingsRepository.LANG_RU
        } else {
            SettingsRepository.LANG_EN
        }
    }
}
