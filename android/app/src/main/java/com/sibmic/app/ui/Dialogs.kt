package com.sibmic.app.ui

import android.content.Intent
import android.net.Uri
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.unit.dp
import com.sibmic.app.R
import com.sibmic.app.ui.theme.AccentBlueLight
import com.sibmic.app.ui.theme.SurfaceDark
import com.sibmic.app.ui.theme.TextPrimary
import com.sibmic.app.ui.theme.TextSecondary

/** Диалог смены порта. */
@Composable
fun PortDialog(currentPort: Int, onDismiss: () -> Unit, onSave: (Int) -> Unit) {
    val context = LocalContext.current
    var text by remember { mutableStateOf(currentPort.toString()) }
    var error by remember { mutableStateOf<String?>(null) }

    AlertDialog(
        onDismissRequest = onDismiss,
        containerColor = SurfaceDark,
        title = { Text(context.getString(R.string.port_dialog_title), color = TextPrimary) },
        text = {
            Column {
                Text(
                    text = context.getString(R.string.port_dialog_description),
                    style = MaterialTheme.typography.bodyMedium,
                    color = TextSecondary
                )
                Spacer(Modifier.height(12.dp))
                OutlinedTextField(
                    value = text,
                    onValueChange = {
                        text = it.filter(Char::isDigit).take(5)
                        error = null
                    },
                    singleLine = true,
                    label = { Text(context.getString(R.string.port_field_label)) },
                    keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Number),
                    isError = error != null
                )
                if (error != null) {
                    Spacer(Modifier.height(6.dp))
                    Text(
                        text = error.orEmpty(),
                        style = MaterialTheme.typography.bodySmall,
                        color = MaterialTheme.colorScheme.error
                    )
                }
            }
        },
        confirmButton = {
            TextButton(
                onClick = {
                    val value = text.toIntOrNull()
                    if (value == null || value !in 1..65535) {
                        error = context.getString(R.string.port_invalid_error)
                    } else {
                        onSave(value)
                        onDismiss()
                    }
                }
            ) {
                Text(context.getString(R.string.action_save), color = AccentBlueLight)
            }
        },
        dismissButton = {
            TextButton(onClick = onDismiss) {
                Text(context.getString(R.string.action_cancel), color = TextSecondary)
            }
        }
    )
}

private const val AUTHOR_URL = "https://github.com/Stengllozzz/SiB-Mic"

/** Информация о приложении. */
@Composable
fun AboutDialog(version: String, onDismiss: () -> Unit) {
    val context = LocalContext.current
    AlertDialog(
        onDismissRequest = onDismiss,
        containerColor = SurfaceDark,
        title = { Text("SiB-Mic", color = TextPrimary) },
        text = {
            Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
                Text(
                    text = context.getString(R.string.about_version, version),
                    color = TextSecondary
                )
                Text(
                    text = context.getString(R.string.about_description),
                    style = MaterialTheme.typography.bodyMedium,
                    color = TextPrimary
                )
                Text(
                    text = context.getString(R.string.about_format),
                    style = MaterialTheme.typography.bodySmall,
                    color = TextSecondary
                )
                Text(
                    text = context.getString(R.string.developer_text),
                    style = MaterialTheme.typography.bodyMedium,
                    color = AccentBlueLight,
                    modifier = Modifier.clickable {
                        val intent = Intent(Intent.ACTION_VIEW, Uri.parse(AUTHOR_URL))
                        runCatching { context.startActivity(intent) }
                    }
                )
            }
        },
        confirmButton = {
            TextButton(onClick = onDismiss) {
                Text(context.getString(R.string.action_close), color = AccentBlueLight)
            }
        }
    )
}

/** Первый запуск: объяснение, зачем нужны разрешения. */
@Composable
fun PermissionsDialog(onDismiss: () -> Unit, onRequest: () -> Unit) {
    val context = LocalContext.current
    AlertDialog(
        onDismissRequest = onDismiss,
        containerColor = SurfaceDark,
        title = { Text(context.getString(R.string.permissions_title), color = TextPrimary) },
        text = {
            Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
                PermissionLine(context.getString(R.string.permission_audio))
                PermissionLine(context.getString(R.string.permission_internet))
                PermissionLine(context.getString(R.string.permission_foreground))
                PermissionLine(context.getString(R.string.permission_notifications))
                Spacer(Modifier.height(4.dp))
                Text(
                    text = context.getString(R.string.permissions_mic_note),
                    style = MaterialTheme.typography.bodySmall,
                    color = TextSecondary
                )
            }
        },
        confirmButton = {
            TextButton(
                onClick = {
                    onDismiss()
                    onRequest()
                }
            ) {
                Text(context.getString(R.string.action_ok), color = AccentBlueLight)
            }
        }
    )
}

@Composable
private fun PermissionLine(text: String) {
    Text(
        text = "•  $text",
        style = MaterialTheme.typography.bodyMedium,
        color = TextPrimary
    )
}
