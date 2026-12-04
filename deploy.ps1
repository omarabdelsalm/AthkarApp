$adb = 'C:\Users\omar\AppData\Local\Android\Sdk\platform-tools\adb.exe'
Write-Host "Waiting for device..."
& $adb wait-for-device
while ((& $adb shell getprop sys.boot_completed).Trim() -ne '1') {
    Write-Host "Still booting..."
    Start-Sleep -Seconds 2
}
Write-Host "Device booted! Installing APK..."
& $adb install -r 'C:\Users\omar\Desktop\AthkarApp\AthkarApp\bin\Debug\net9.0-android\android-x64\com.almanar.athkarapp-Signed.apk'
Write-Host "Launching app..."
& $adb shell monkey -p com.almanar.athkarapp -c android.intent.category.LAUNCHER 1
Write-Host "Done!"
