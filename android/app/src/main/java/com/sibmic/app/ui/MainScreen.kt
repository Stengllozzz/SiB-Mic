package com.sibmic.app.ui

import android.widget.Toast
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.selection.selectable
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.selection.SelectionContainer
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.Menu
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.Card
import androidx.compose.material3.CardDefaults
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Scaffold
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.TopAppBar
import androidx.compose.material3.TopAppBarDefaults
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.platform.LocalClipboardManager
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.text.AnnotatedString
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.sibmic.app.R
import com.sibmic.app.data.Transport
import com.sibmic.app.net.IpResult
import com.sibmic.app.service.MicState
import com.sibmic.app.ui.theme.AccentBlue
import com.sibmic.app.ui.theme.BackgroundDark
import com.sibmic.app.ui.theme.DividerColor
import com.sibmic.app.ui.theme.MonoTechStyle
import com.sibmic.app.ui.theme.StatusGreen
import com.sibmic.app.ui.theme.StatusRed
import com.sibmic.app.ui.theme.StatusYellow
import com.sibmic.app.ui.theme.StopRed
import com.sibmic.app.ui.theme.SurfaceDark
import com.sibmic.app.ui.theme.SurfaceElevated
import com.sibmic.app.ui.theme.TextPrimary
import com.sibmic.app.ui.theme.TextSecondary

/** Главный экран: IP, порт, старт/стоп, выбор интерфейса. */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun MainScreen(
    ip: IpResult?,
    transport: Transport,
    port: Int,
    micState: MicState,
    hasMicPermission: Boolean,
    onMenu: () -> Unit,
    onStart: () -> Unit,
    onStop: () -> Unit,
    onTransportChange: (Transport) -> Unit,
    onRefreshIp: () -> Unit,
    onRequestPermissions: () -> Unit,
) {
    val context = LocalContext.current
    val clipboard = LocalClipboardManager.current

    Scaffold(
        containerColor = BackgroundDark,
        topBar = {
            TopAppBar(
                title = { Text("SiB-Mic", fontWeight = FontWeight.SemiBold) },
                navigationIcon = {
                    IconButton(onClick = onMenu) {
                        Icon(
                            Icons.Filled.Menu,
                            contentDescription = context.getString(R.string.menu_content_desc),
                            tint = TextPrimary
                        )
                    }
                },
                colors = TopAppBarDefaults.topAppBarColors(
                    containerColor = SurfaceDark,
                    titleContentColor = TextPrimary
                )
            )
        }
    ) { padding ->
        Column(
            modifier = Modifier
                .padding(padding)
                .fillMaxSize()
                .verticalScroll(rememberScrollState())
                .padding(horizontal = 20.dp, vertical = 18.dp),
            verticalArrangement = Arrangement.spacedBy(14.dp)
        ) {
            if (!hasMicPermission) {
                PermissionWarning(onRequestPermissions)
            }

            // IP-адрес для ПК (в USB-режиме не нужен)
            if (transport == Transport.USB) {
                Column {
                    Text(
                        text = "USB (ADB)",
                        style = MaterialTheme.typography.bodyLarge,
                        color = TextSecondary
                    )
                    Spacer(Modifier.height(4.dp))
                    SelectionContainer {
                        Text(
                            text = context.getString(R.string.ip_not_needed),
                            style = MonoTechStyle,
                            color = TextPrimary
                        )
                    }
                    Spacer(Modifier.height(4.dp))
                    Text(
                        text = context.getString(R.string.usb_hint),
                        style = MaterialTheme.typography.bodySmall,
                        color = TextSecondary
                    )
                }
            } else {
                Column {
                    Row(verticalAlignment = Alignment.CenterVertically) {
                        Text(
                            text = context.getString(R.string.ip_for_pc),
                            style = MaterialTheme.typography.bodyLarge,
                            color = TextSecondary,
                            modifier = Modifier.weight(1f)
                        )
                        TextButton(
                            onClick = {
                                ip?.let {
                                    clipboard.setText(AnnotatedString(it.address))
                                    Toast.makeText(
                                        context,
                                        context.getString(R.string.ip_copied),
                                        Toast.LENGTH_SHORT
                                    ).show()
                                }
                            },
                            enabled = ip != null
                        ) {
                            Text(
                                text = context.getString(R.string.copy),
                                color = if (ip != null) AccentBlueSoft else TextSecondary
                            )
                        }
                    }
                    SelectionContainer {
                        Text(
                            text = ip?.address ?: context.getString(R.string.no_network),
                            style = MonoTechStyle,
                            color = if (ip != null) TextPrimary else StatusYellow
                        )
                    }
                    Spacer(Modifier.height(4.dp))
                    Text(
                        text = if (ip != null) {
                            context.getString(R.string.interface_label, ip.interfaceName)
                        } else {
                            context.getString(R.string.connect_wifi)
                        },
                        style = MaterialTheme.typography.bodySmall,
                        color = TextSecondary
                    )
                }
            }

            // Порт
            Row(
                modifier = Modifier
                    .fillMaxWidth()
                    .background(SurfaceDark, RoundedCornerShape(8.dp))
                    .padding(horizontal = 16.dp, vertical = 14.dp),
                verticalAlignment = Alignment.CenterVertically
            ) {
                Text(
                    text = context.getString(R.string.port_label),
                    style = MaterialTheme.typography.bodyLarge,
                    color = TextSecondary
                )
                Spacer(Modifier.width(12.dp))
                Text(
                    text = port.toString(),
                    style = MaterialTheme.typography.titleLarge,
                    fontFamily = FontFamily.Monospace,
                    color = TextPrimary
                )
                Spacer(Modifier.weight(1f))
                Text(
                    text = if (transport == Transport.USB) "TCP" else "UDP",
                    style = MaterialTheme.typography.bodySmall,
                    color = TextSecondary
                )
            }

            // Статус
            StatusLine(micState)

            // Старт / Стоп
            Button(
                onClick = {
                    when {
                        micState.running -> onStop()
                        !hasMicPermission -> onRequestPermissions()
                        else -> onStart()
                    }
                },
                modifier = Modifier
                    .fillMaxWidth()
                    .height(60.dp),
                shape = RoundedCornerShape(6.dp),
                colors = ButtonDefaults.buttonColors(
                    containerColor = if (micState.running) StopRed else AccentBlue,
                    contentColor = Color.White
                ),
                elevation = ButtonDefaults.buttonElevation(defaultElevation = 2.dp)
            ) {
                Text(
                    text = context.getString(
                        if (micState.running) R.string.action_stop else R.string.action_start
                    ),
                    fontSize = 20.sp,
                    fontWeight = FontWeight.Medium
                )
            }

            // Выбор интерфейса
            Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
                Text(
                    text = context.getString(R.string.transport_section_title),
                    style = MaterialTheme.typography.bodyMedium,
                    color = TextSecondary
                )
                TransportSwitch(
                    selected = transport,
                    enabled = !micState.running,
                    onSelect = onTransportChange
                )
                Text(
                    text = context.getString(
                        if (transport == Transport.USB) {
                            R.string.transport_usb_desc
                        } else {
                            R.string.transport_wifi_desc
                        }
                    ),
                    style = MaterialTheme.typography.bodySmall,
                    color = TextSecondary
                )
                if (micState.running) {
                    Text(
                        text = context.getString(R.string.transport_change_stop_hint),
                        style = MaterialTheme.typography.bodySmall,
                        color = StatusYellow
                    )
                }
            }

            if (ip == null && transport == Transport.WIFI) {
                TextButton(onClick = onRefreshIp) {
                    Text(context.getString(R.string.refresh_ip), color = AccentBlueSoft)
                }
            }

            HorizontalDivider(color = DividerColor)

            // Порядок подключения
            Card(
                colors = CardDefaults.cardColors(containerColor = SurfaceDark),
                shape = RoundedCornerShape(8.dp),
                modifier = Modifier.fillMaxWidth()
            ) {
                Column(
                    modifier = Modifier.padding(16.dp),
                    verticalArrangement = Arrangement.spacedBy(8.dp)
                ) {
                    Text(
                        text = context.getString(R.string.how_to_connect),
                        style = MaterialTheme.typography.titleMedium,
                        color = TextPrimary
                    )
                    Text(
                        text = context.getString(
                            if (transport == Transport.USB) R.string.step_1_usb else R.string.step_1_wifi
                        ),
                        style = MaterialTheme.typography.bodyMedium,
                        color = TextSecondary
                    )
                    Text(
                        text = context.getString(
                            if (transport == Transport.USB) R.string.step_2_usb else R.string.step_2_wifi
                        ),
                        style = MaterialTheme.typography.bodyMedium,
                        color = TextSecondary
                    )
                    Text(
                        text = context.getString(
                            if (transport == Transport.USB) R.string.step_3_usb else R.string.step_3_wifi
                        ),
                        style = MaterialTheme.typography.bodyMedium,
                        color = TextSecondary
                    )
                }
            }
        }
    }
}

private val AccentBlueSoft = Color(0xFF8FB0CF)

@Composable
private fun StatusLine(state: MicState) {
    val context = LocalContext.current
    val (dotColor, text) = when {
        state.error != null -> StatusRed to
            context.getString(R.string.status_error, state.error.orEmpty())
        !state.running -> TextSecondary to context.getString(R.string.status_stopped)
        state.sending && state.peer != null -> StatusGreen to
            context.getString(R.string.status_sending, state.peer.orEmpty())
        state.peer != null -> StatusYellow to
            context.getString(R.string.status_waiting_peer, state.peer.orEmpty())
        else -> StatusYellow to context.getString(R.string.status_waiting)
    }

    Row(
        modifier = Modifier
            .fillMaxWidth()
            .background(SurfaceDark, RoundedCornerShape(8.dp))
            .padding(horizontal = 16.dp, vertical = 12.dp),
        verticalAlignment = Alignment.CenterVertically
    ) {
        Box(
            modifier = Modifier
                .width(10.dp)
                .height(10.dp)
                .background(dotColor, CircleShape)
        )
        Spacer(Modifier.width(10.dp))
        Text(
            text = text,
            style = MaterialTheme.typography.bodyMedium,
            color = if (state.error != null) StatusRed else TextPrimary,
            modifier = Modifier.weight(1f)
        )
    }
}

@Composable
private fun TransportSwitch(
    selected: Transport,
    enabled: Boolean,
    onSelect: (Transport) -> Unit
) {
    Row(
        modifier = Modifier
            .fillMaxWidth()
            .background(SurfaceDark, RoundedCornerShape(8.dp))
            .padding(4.dp)
    ) {
        Transport.entries.forEach { transport ->
            val active = transport == selected
            Box(
                modifier = Modifier
                    .weight(1f)
                    .background(
                        color = if (active) AccentBlue else Color.Transparent,
                        shape = RoundedCornerShape(6.dp)
                    )
                    .selectable(
                        selected = active,
                        enabled = enabled,
                        onClick = { onSelect(transport) }
                    )
                    .padding(vertical = 12.dp),
                contentAlignment = Alignment.Center
            ) {
                Text(
                    text = transport.title,
                    style = MaterialTheme.typography.labelLarge,
                    color = when {
                        active -> Color.White
                        enabled -> TextSecondary
                        else -> TextSecondary.copy(alpha = 0.45f)
                    }
                )
            }
        }
    }
}

@Composable
private fun PermissionWarning(onRequest: () -> Unit) {
    val context = LocalContext.current
    Card(
        colors = CardDefaults.cardColors(containerColor = SurfaceElevated),
        shape = RoundedCornerShape(8.dp),
        modifier = Modifier.fillMaxWidth()
    ) {
        Column(
            modifier = Modifier.padding(16.dp),
            verticalArrangement = Arrangement.spacedBy(6.dp)
        ) {
            Text(
                text = context.getString(R.string.mic_permission_missing_title),
                style = MaterialTheme.typography.titleMedium,
                color = StatusYellow
            )
            Text(
                text = context.getString(R.string.mic_permission_missing_desc),
                style = MaterialTheme.typography.bodyMedium,
                color = TextSecondary
            )
            TextButton(onClick = onRequest, modifier = Modifier.align(Alignment.End)) {
                Text(
                    text = context.getString(R.string.request_again),
                    color = AccentBlueSoft,
                    textAlign = TextAlign.End
                )
            }
        }
    }
}
