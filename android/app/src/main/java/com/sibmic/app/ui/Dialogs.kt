package com.sibmic.app.ui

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
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.unit.dp
import com.sibmic.app.ui.theme.AccentBlueLight
import com.sibmic.app.ui.theme.SurfaceDark
import com.sibmic.app.ui.theme.TextPrimary
import com.sibmic.app.ui.theme.TextSecondary

/** Диалог смены порта. */
@Composable
fun PortDialog(currentPort: Int, onDismiss: () -> Unit, onSave: (Int) -> Unit) {
    var text by remember { mutableStateOf(currentPort.toString()) }
    var error by remember { mutableStateOf<String?>(null) }

    AlertDialog(
        onDismissRequest = onDismiss,
        containerColor = SurfaceDark,
        title = { Text("Изменить порт", color = TextPrimary) },
        text = {
            Column {
                Text(
                    text = "Порт должен совпадать с портом в ПК-программе. По умолчанию 5000.",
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
                    label = { Text("Порт") },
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
                        error = "Введите число от 1 до 65535"
                    } else {
                        onSave(value)
                        onDismiss()
                    }
                }
            ) {
                Text("Сохранить", color = AccentBlueLight)
            }
        },
        dismissButton = {
            TextButton(onClick = onDismiss) {
                Text("Отмена", color = TextSecondary)
            }
        }
    )
}

/** Информация о приложении. */
@Composable
fun AboutDialog(version: String, onDismiss: () -> Unit) {
    AlertDialog(
        onDismissRequest = onDismiss,
        containerColor = SurfaceDark,
        title = { Text("SiB-Mic", color = TextPrimary) },
        text = {
            Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
                Text("Версия $version", color = TextSecondary)
                Text(
                    "Передаёт звук с микрофона телефона на ПК по Wi-Fi (UDP) или USB (ADB/TCP). " +
                        "На ПК звук попадает в виртуальный кабель VB-CABLE и используется " +
                        "как микрофон в Discord, Zoom, OBS и других программах.",
                    style = MaterialTheme.typography.bodyMedium,
                    color = TextPrimary
                )
                Text(
                    "Формат: PCM 16-bit mono, 48 кГц. Порт по умолчанию 5000.",
                    style = MaterialTheme.typography.bodySmall,
                    color = TextSecondary
                )
            }
        },
        confirmButton = {
            TextButton(onClick = onDismiss) {
                Text("Закрыть", color = AccentBlueLight)
            }
        }
    )
}

/** Первый запуск: объяснение, зачем нужны разрешения. */
@Composable
fun PermissionsDialog(onDismiss: () -> Unit, onRequest: () -> Unit) {
    AlertDialog(
        onDismissRequest = onDismiss,
        containerColor = SurfaceDark,
        title = { Text("Требуемые разрешения", color = TextPrimary) },
        text = {
            Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
                PermissionLine("Запись аудио (микрофон)")
                PermissionLine("Доступ к интернету")
                PermissionLine("Работа в фоне (foreground service)")
                PermissionLine("Уведомления (Android 13+)")
                Spacer(Modifier.height(4.dp))
                Text(
                    "Без доступа к микрофону приложение не сможет передавать звук.",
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
                Text("ОК", color = AccentBlueLight)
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
