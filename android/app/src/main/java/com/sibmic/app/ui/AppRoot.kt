package com.sibmic.app.ui

import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.ModalDrawerSheet
import androidx.compose.material3.ModalNavigationDrawer
import androidx.compose.material3.Text
import androidx.compose.material3.rememberDrawerState
import androidx.compose.material3.DrawerValue
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import com.sibmic.app.BuildConfig
import com.sibmic.app.ui.theme.DividerColor
import com.sibmic.app.ui.theme.SurfaceDark
import com.sibmic.app.ui.theme.TextPrimary
import com.sibmic.app.ui.theme.TextSecondary
import kotlinx.coroutines.launch

/**
 * Корневой экран: боковое меню, навигация «главный / логи», диалоги.
 * Разрешения запрашиваются в MainActivity, здесь только диалог-объяснение.
 */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun AppRoot(
    viewModel: MainViewModel,
    hasMicPermission: Boolean,
    onRequestPermissions: () -> Unit,
) {
    val drawerState = rememberDrawerState(DrawerValue.Closed)
    val scope = rememberCoroutineScope()

    var screen by rememberSaveable { mutableStateOf("main") }
    var showPortDialog by rememberSaveable { mutableStateOf(false) }
    var showAboutDialog by rememberSaveable { mutableStateOf(false) }
    var introChecked by rememberSaveable { mutableStateOf(false) }
    var introVisible by rememberSaveable { mutableStateOf(false) }

    val port by viewModel.port.collectAsStateWithLifecycle()
    val transport by viewModel.transport.collectAsStateWithLifecycle()
    val ip by viewModel.ip.collectAsStateWithLifecycle()
    val micState by viewModel.micState.collectAsStateWithLifecycle()
    val logs by viewModel.logs.collectAsStateWithLifecycle()

    LaunchedEffect(Unit) {
        if (!introChecked) {
            introChecked = true
            if (!hasMicPermission) introVisible = true
        }
    }

    ModalNavigationDrawer(
        drawerState = drawerState,
        drawerContent = {
            ModalDrawerSheet(
                drawerContainerColor = SurfaceDark,
                drawerContentColor = TextPrimary
            ) {
                DrawerContent(
                    version = BuildConfig.VERSION_NAME,
                    onAbout = {
                        scope.launch { drawerState.close() }
                        showAboutDialog = true
                    },
                    onLogs = {
                        scope.launch { drawerState.close() }
                        screen = "logs"
                    },
                    onPort = {
                        scope.launch { drawerState.close() }
                        showPortDialog = true
                    }
                )
            }
        }
    ) {
        if (screen == "logs") {
            LogsScreen(
                lines = logs,
                onBack = { screen = "main" },
                onClear = viewModel::clearLogs
            )
        } else {
            MainScreen(
                ip = ip,
                transport = transport,
                port = port,
                micState = micState,
                hasMicPermission = hasMicPermission,
                onMenu = { scope.launch { drawerState.open() } },
                onStart = viewModel::start,
                onStop = viewModel::stop,
                onTransportChange = viewModel::setTransport,
                onRefreshIp = viewModel::refreshIp,
                onRequestPermissions = onRequestPermissions
            )
        }
    }

    if (introVisible) {
        PermissionsDialog(
            onDismiss = { introVisible = false },
            onRequest = onRequestPermissions
        )
    }

    if (showPortDialog) {
        PortDialog(
            currentPort = port,
            onDismiss = { showPortDialog = false },
            onSave = viewModel::setPort
        )
    }

    if (showAboutDialog) {
        AboutDialog(
            version = BuildConfig.VERSION_NAME,
            onDismiss = { showAboutDialog = false }
        )
    }
}

@Composable
private fun DrawerContent(
    version: String,
    onAbout: () -> Unit,
    onLogs: () -> Unit,
    onPort: () -> Unit,
) {
    Column(
        modifier = Modifier
            .fillMaxHeight()
            .padding(vertical = 24.dp)
    ) {
        Column(modifier = Modifier.padding(horizontal = 20.dp)) {
            Text(
                text = "SiB-Mic",
                fontSize = 28.sp,
                fontWeight = FontWeight.Bold,
                color = TextPrimary
            )
            Text(
                text = "версия $version",
                style = MaterialTheme.typography.bodySmall,
                color = TextSecondary
            )
            Spacer(Modifier.height(4.dp))
            Text(
                text = "Микрофон телефона для ПК",
                style = MaterialTheme.typography.bodySmall,
                color = TextSecondary
            )
        }

        Spacer(Modifier.height(18.dp))
        HorizontalDivider(color = DividerColor)
        Spacer(Modifier.height(8.dp))

        DrawerItem("SiB-Mic", "О программе", onAbout)
        DrawerItem("Логи", "События и ошибки", onLogs)
        DrawerItem("Изменить порт", "Порт UDP (Wi-Fi) или TCP (USB)", onPort)

        Spacer(Modifier.weight(1f))
        Text(
            text = "PCM 16-bit mono · 48 кГц",
            style = MaterialTheme.typography.bodySmall,
            color = TextSecondary,
            modifier = Modifier.padding(horizontal = 20.dp)
        )
    }
}

@Composable
private fun DrawerItem(title: String, subtitle: String, onClick: () -> Unit) {
    Column(
        modifier = Modifier
            .fillMaxWidth()
            .clickable(onClick = onClick)
            .padding(horizontal = 20.dp, vertical = 14.dp),
        verticalArrangement = Arrangement.spacedBy(2.dp)
    ) {
        Text(
            text = title,
            style = MaterialTheme.typography.titleMedium,
            color = TextPrimary
        )
        Text(
            text = subtitle,
            style = MaterialTheme.typography.bodySmall,
            color = TextSecondary
        )
    }
}
