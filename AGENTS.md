# AGENTS.md

## Обязательные проверки после изменений

После любых изменений в C#-коде (файлы `*.cs`, проекты `*.csproj`, `SiBMic.sln`) обязательно запускайте unit-тесты и все самотесты `SiBMic.TestSender`:

```powershell
dotnet test tests\SiBMic.Core.Tests\SiBMic.Core.Tests.csproj
dotnet run --project src\SiBMic.TestSender\SiBMic.TestSender.csproj -- --selftest
dotnet run --project src\SiBMic.TestSender\SiBMic.TestSender.csproj -- --handshake-selftest
dotnet run --project src\SiBMic.TestSender\SiBMic.TestSender.csproj -- --tcp-selftest
```

Ожидаемый результат: все тесты проходят, каждый самотест выводит `RESULT: PASS`.

После любых изменений в каталоге `android/` обязательно запускайте Android unit-тесты:

```powershell
cd android
.\gradlew.bat testDebugUnitTest
```
