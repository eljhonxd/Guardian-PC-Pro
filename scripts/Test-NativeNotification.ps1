function Invoke-NativeNotificationAudit {
    Run-Case 'Alerta real de cambios y clasificación desde el instalado' {
        Open-Section 'Monitor de archivos'
        Choose-Folder $fixture
        [void](Wait-Until { Find-Cell $script:main 'Carpetas activas: 1.' } 'Guardian no activó la carpeta sintética.')
        for ($i = 0; $i -lt 44; $i++) {
            Set-Content -LiteralPath (Join-Path $fixture "aviso-$i.txt") -Encoding Ascii -Value 'Prueba inocua'
        }
        for ($i = 0; $i -lt 44; $i++) {
            Rename-Item -LiteralPath (Join-Path $fixture "aviso-$i.txt") -NewName "aviso-renombrado-$i.txt"
        }
        Open-Section 'Historial'
        Set-Filter $script:main 'Buscar por aplicación o actividad' 'Ráfaga de cambios en carpeta'
        $entry = Wait-Until {
            Press-UiButton $script:main 'Filtrar'
            $grid = Find-Control $script:main '' $controlType::DataGrid -Visible
            if ($grid) { Find-Cell $grid 'Ráfaga de cambios en carpeta' }
        } 'La alerta sintética no apareció en el historial.' 25
        Select-GridRow $entry
        [void](Wait-Until { Find-Cell $script:main 'Actividad por revisar' } 'El aviso no se clasificó para revisión.')
        [void](Save-Png $script:main '27-alerta-inofensiva')
        'El historial conservó la alerta para revisión tras renombrados inocuos.'
    }
    try {
        Add-Type -AssemblyName System.Runtime.WindowsRuntime
        [void][Windows.UI.Notifications.ToastNotifier,Windows.UI.Notifications,ContentType=WindowsRuntime]
        [void][Windows.UI.Notifications.NotificationSetting,Windows.UI.Notifications,ContentType=WindowsRuntime]
        [void][Windows.UI.Notifications.ToastNotificationHistory,Windows.UI.Notifications,ContentType=WindowsRuntime]
        [void][Windows.UI.Notifications.ToastNotification,Windows.UI.Notifications,ContentType=WindowsRuntime]
        $manager = [Windows.UI.Notifications.ToastNotificationManager,Windows.UI.Notifications,ContentType=WindowsRuntime]
        $notifier = $manager::CreateToastNotifier('Guardian.PCPro')
        if ($null -eq $notifier) { throw 'Windows no devolvió un notificador para la identidad instalada.' }
        $setting = $notifier.Setting
        $report = [ordered]@{ disponibilidad=[string]$setting; avisoEnHistorial=$false; accionVisible=$false }
        $history = $manager::History
        if ($null -eq $history) { throw 'Windows no expuso el historial de notificaciones.' }
        $items = $history.GetHistory('Guardian.PCPro')
        foreach ($item in $items) {
            $xml = $item.Content.GetXml()
            if ($xml.Contains('Actividad para revisar') -and $xml.Contains('guardianpcpro-local://sensores')) {
                $report.avisoEnHistorial = $true
                break
            }
        }
        if ($report.avisoEnHistorial) {
            Add-Result 'Notificación nativa en la colección de Windows' 'PASA' 'Windows conservó el aviso de Guardian con su acción de sensores.'
        }
        else {
            Add-Result 'Notificación nativa en la colección de Windows' 'PENDIENTE' "La colección no expuso el aviso. Configuración de Windows: $($report.disponibilidad)."
        }
        $desktopRoot = $elementType::RootElement
        foreach ($window in $desktopRoot.FindAll($scope::Children, [Windows.Automation.Condition]::TrueCondition)) {
            if ($window.Current.ProcessId -eq $script:appProcess.Id -or $window.Current.IsOffscreen) { continue }
            $action = Find-Control $window 'Ver sensores' $controlType::Button -Visible
            if (-not $action -or -not (Find-Control $window 'Actividad para revisar' $controlType::Text -Visible)) { continue }
            $action.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
            [void](Assert-Visible $script:main 'Comprobar este equipo' $controlType::Button)
            $report.accionVisible = $true
            Add-Result 'Acción Ver sensores del aviso mostrado' 'PASA' 'La acción de Windows abrió Diagnóstico.'
            break
        }
        if (-not $report.accionVisible) {
            Add-Result 'Acción Ver sensores del aviso mostrado' 'PENDIENTE' 'La sesión no expuso su botón en el árbol gráfico disponible.'
        }
        $report | ConvertTo-Json -Depth 4 | Set-Content -Encoding utf8 (Join-Path $OutputDirectory 'notificacion-windows.json')
    }
    catch {
        $errorLog = [ordered]@{
            tipo = $_.Exception.GetType().FullName
            mensaje = $_.Exception.Message
            codigo = ('0x{0:X8}' -f $_.Exception.HResult)
            linea = $_.InvocationInfo.ScriptLineNumber
        }
        $errorLog | ConvertTo-Json | Set-Content -Encoding utf8 (Join-Path $OutputDirectory 'notificacion-windows-error.json')
        Add-Result 'Comprobación del aviso en Windows' 'PENDIENTE' $errorLog.mensaje
    }
}
