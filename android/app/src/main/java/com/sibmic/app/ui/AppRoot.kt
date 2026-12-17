package com.sibmic.app.ui

import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.ModalDrawerSheet
import androidx.compose.material3.ModalNavigationDrawer
import androidx.compose.material3.Text
import androidx.compose.material3.DrawerValue
import androidx.compose.material3.rememberDrawerState
import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import com.sibmic.app.BuildConfig
import com.sibmic.app.R
import com.sibmic.app.data.LocalizedContext
import com.sibmic.app.data.SettingsRepository
import com.sibmic.app.ui.theme.AccentBlue
import com.sibmic.app.ui.theme.DividerColor
import com.sibmic.app.ui.theme.SurfaceDark
import com.sibmic.app.ui.theme.SurfaceElevated
import com.sibmic.app.ui.theme.TextPrimary
import com.sibmic.app.ui.theme.TextSecondary
import kotlinx.coroutines.launch

/**
 * Корневой экран: боковое меню, навигация «главный / логи», диалоги.
 * Разрешения запрашиваются в MainActivity, здесь только диалог-объяснение.
 */
@Composable
fun AppRoot(
    viewModel: MainViewModel,
    hasMicPermission: Boolean,
    onRequestPermissions: () -> Unit,
) {
    val language by viewModel.language.collectAsStateWithLifecycle()
    // При первом запуске сразу применяем автоопределённый язык до отрисовки экрана.
    val effectiveLanguage = LocalizedContext.resolveLanguage(language)
    val baseContext = LocalContext.current
    val localizedContext = remember(effectiveLanguage, baseContext) {
        LocalizedContext.getContext(baseContext, effectiveLanguage)
    }

    CompositionLocalProvider(LocalContext provides localizedContext) {
        AppContent(
            viewModel = viewModel,
            hasMicPermission = hasMicPermission,
            onRequestPermissions = onRequestPermissions,
            language = effectiveLanguage,
            onLanguageChange = viewModel::setLanguage
        )
    }
}

@OptIn(ExperimentalMaterial3Api::class)
@Composable
private fun AppContent(
    viewModel: MainViewModel,
    hasMicPermission: Boolean,
    onRequestPermissions: () -> Unit,
    language: String,
    onLanguageChange: (String) -> Unit,
) {
    val context = LocalContext.current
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
                    currentLanguage = language,
                    onLanguageChange = onLanguageChange,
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
    currentLanguage: String,
    onLanguageChange: (String) -> Unit,
    onAbout: () -> Unit,
    onLogs: () -> Unit,
    onPort: () -> Unit,
) {
    val context = LocalContext.current
    Column(
        modifier = Modifier
            .fillMaxHeight()
            .padding(vertical = 24.dp)
    ) {
        Column(modifier = Modifier.padding(horizontal = 20.dp)) {
            Text(
                text = context.getString(R.string.app_name),
                fontSize = 28.sp,
                fontWeight = FontWeight.Bold,
                color = TextPrimary
            )
            Text(
                text = context.getString(R.string.drawer_version, version),
                style = MaterialTheme.typography.bodySmall,
                color = TextSecondary
            )
            Spacer(Modifier.height(4.dp))
            Text(
                text = context.getString(R.string.drawer_subtitle),
                style = MaterialTheme.typography.bodySmall,
                color = TextSecondary
            )
        }

        Spacer(Modifier.height(18.dp))
        HorizontalDivider(color = DividerColor)
        Spacer(Modifier.height(8.dp))

        DrawerItem(
            context.getString(R.string.drawer_about_title),
            context.getString(R.string.drawer_about_subtitle),
            onAbout
        )
        DrawerItem(
            context.getString(R.string.logs_title),
            context.getString(R.string.drawer_logs_subtitle),
            onLogs
        )
        DrawerItem(
            context.getString(R.string.port_dialog_title),
            context.getString(R.string.drawer_port_subtitle),
            onPort
        )

        Spacer(Modifier.height(8.dp))
        HorizontalDivider(color = DividerColor)
        Spacer(Modifier.height(12.dp))

        Column(
            modifier = Modifier.padding(horizontal = 20.dp),
            verticalArrangement = Arrangement.spacedBy(8.dp)
        ) {
            Text(
                text = context.getString(R.string.language_title),
                style = MaterialTheme.typography.bodySmall,
                color = TextSecondary
            )
            Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                LanguageOption(
                    text = context.getString(R.string.language_russian),
                    selected = currentLanguage == SettingsRepository.LANG_RU,
                    onClick = { onLanguageChange(SettingsRepository.LANG_RU) }
                )
                LanguageOption(
                    text = context.getString(R.string.language_english),
                    selected = currentLanguage == SettingsRepository.LANG_EN,
                    onClick = { onLanguageChange(SettingsRepository.LANG_EN) }
                )
            }
        }

        Spacer(Modifier.weight(1f))
        Text(
            text = context.getString(R.string.drawer_format),
            style = MaterialTheme.typography.bodySmall,
            color = TextSecondary,
            modifier = Modifier.padding(horizontal = 20.dp)
        )
    }
}

@Composable
private fun LanguageOption(text: String, selected: Boolean, onClick: () -> Unit) {
    Box(
        modifier = Modifier
            .background(
                color = if (selected) AccentBlue else SurfaceElevated,
                shape = RoundedCornerShape(6.dp)
            )
            .clickable(onClick = onClick)
            .padding(horizontal = 14.dp, vertical = 8.dp),
        contentAlignment = Alignment.Center
    ) {
        Text(
            text = text,
            style = MaterialTheme.typography.titleMedium,
            color = if (selected) Color.White else TextPrimary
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
