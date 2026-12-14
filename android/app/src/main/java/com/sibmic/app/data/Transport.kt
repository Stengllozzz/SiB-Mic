package com.sibmic.app.data

/** Сетевой интерфейс, по которому телефон доступен ПК. */
enum class Transport {
    WIFI,
    USB;

    val title: String
        get() = when (this) {
            WIFI -> "Wi-Fi"
            USB -> "USB (ADB)"
        }
}
