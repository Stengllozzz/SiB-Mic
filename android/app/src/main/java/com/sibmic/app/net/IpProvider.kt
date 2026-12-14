package com.sibmic.app.net

import android.content.Context
import android.net.ConnectivityManager
import android.net.NetworkCapabilities
import com.sibmic.app.data.Transport
import java.net.Inet4Address
import java.net.NetworkInterface

/** Найденный адрес и имя интерфейса (для подсказки в UI). */
data class IpResult(val address: String, val interfaceName: String)

/**
 * Определение IPv4-адреса телефона для выбранного интерфейса.
 *
 * Для Wi-Fi обычно wlan0, для USB-тетеринга — rndis0 / usb0.
 * Сокет при этом слушает 0.0.0.0, поэтому важно лишь показать ПК правильный адрес.
 */
object IpProvider {

    private val usbInterfaces = listOf("rndis0", "rndis1", "usb0", "usb1", "eth1")

    fun resolve(context: Context, transport: Transport): IpResult? = when (transport) {
        Transport.WIFI -> wifiAddress() ?: activeWifiAddress(context)
        Transport.USB -> usbAddress()
    }

    private fun wifiAddress(): IpResult? {
        val all = candidates()
        return all.firstOrNull { it.interfaceName.startsWith("wlan") }
            ?: all.firstOrNull { it.interfaceName.startsWith("ap") } // точка доступа
    }

    private fun usbAddress(): IpResult? =
        candidates().firstOrNull { usbInterfaces.contains(it.interfaceName.lowercase()) }

    /** Запасной вариант: адрес активной Wi-Fi-сети из ConnectivityManager. */
    private fun activeWifiAddress(context: Context): IpResult? {
        return runCatching {
            val manager = context.getSystemService(Context.CONNECTIVITY_SERVICE) as ConnectivityManager
            val network = manager.activeNetwork ?: return@runCatching null
            val caps = manager.getNetworkCapabilities(network) ?: return@runCatching null
            if (!caps.hasTransport(NetworkCapabilities.TRANSPORT_WIFI)) return@runCatching null
            manager.getLinkProperties(network)?.linkAddresses
                ?.mapNotNull { it.address }
                ?.filterIsInstance<Inet4Address>()
                ?.firstOrNull { !it.isLoopbackAddress && !it.isLinkLocalAddress }
                ?.hostAddress
                ?.let { IpResult(it, "wlan (active)") }
        }.getOrNull()
    }

    /** Все включённые интерфейсы с глобальным IPv4. */
    private fun candidates(): List<IpResult> {
        val result = mutableListOf<IpResult>()
        runCatching {
            val interfaces = NetworkInterface.getNetworkInterfaces() ?: return emptyList()
            for (nif in interfaces) {
                if (!nif.isUp || nif.isLoopback) continue
                for (address in nif.inetAddresses) {
                    if (address is Inet4Address && !address.isLoopbackAddress && !address.isLinkLocalAddress) {
                        val host = address.hostAddress ?: continue
                        result.add(IpResult(host, nif.name))
                    }
                }
            }
        }
        return result
    }
}
