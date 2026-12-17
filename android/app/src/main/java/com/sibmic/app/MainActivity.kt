package com.sibmic.app

import android.Manifest
import android.content.pm.PackageManager
import android.os.Build
import android.os.Bundle
import androidx.activity.ComponentActivity
import androidx.activity.compose.setContent
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.core.content.ContextCompat
import androidx.lifecycle.Lifecycle
import androidx.lifecycle.compose.LifecycleEventEffect
import androidx.lifecycle.viewmodel.compose.viewModel
import com.sibmic.app.data.LocalizedContext
import com.sibmic.app.data.LogRepository
import com.sibmic.app.ui.AppRoot
import com.sibmic.app.ui.MainViewModel
import com.sibmic.app.ui.theme.SiBMicTheme

class MainActivity : ComponentActivity() {

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        LogRepository.log(s(R.string.log_app_started))

        setContent {
            SiBMicTheme {
                val viewModel: MainViewModel = viewModel()
                var hasMicPermission by remember { mutableStateOf(checkMicPermission()) }

                val permissionLauncher = androidx.activity.compose.rememberLauncherForActivityResult(
                    contract = ActivityResultContracts.RequestMultiplePermissions()
                ) { result ->
                    val granted = result[Manifest.permission.RECORD_AUDIO] ?: checkMicPermission()
                    hasMicPermission = granted
                    if (granted) {
                        LogRepository.log(s(R.string.log_mic_permission_granted))
                    } else {
                        LogRepository.log(s(R.string.log_mic_permission_denied))
                    }
                }

                // Пользователь мог выдать разрешение в системных настройках.
                LifecycleEventEffect(Lifecycle.Event.ON_RESUME) {
                    hasMicPermission = checkMicPermission()
                }

                AppRoot(
                    viewModel = viewModel,
                    hasMicPermission = hasMicPermission,
                    onRequestPermissions = { permissionLauncher.launch(requiredPermissions()) }
                )
            }
        }
    }

    private fun s(id: Int): String =
        LocalizedContext.getContext(this).getString(id)

    private fun checkMicPermission(): Boolean =
        ContextCompat.checkSelfPermission(this, Manifest.permission.RECORD_AUDIO) ==
            PackageManager.PERMISSION_GRANTED

    private fun requiredPermissions(): Array<String> {
        val permissions = mutableListOf(Manifest.permission.RECORD_AUDIO)
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) {
            permissions.add(Manifest.permission.POST_NOTIFICATIONS)
        }
        return permissions.toTypedArray()
    }
}
