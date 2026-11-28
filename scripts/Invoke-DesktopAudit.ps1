function Set-LocalFileDialog([string]$Path) {
    $handle = Wait-Until { Window-DialogHandle $script:mainHandle } 'El selector de archivos no apareció.'
    $dialog = $elementType::FromHandle($handle)
    try {
        $field = Find-Control $dialog '' $controlType::Edit '1001' -Visible
        if (-not $field) {
            $container = Find-Control $dialog '' $null '1148' -Visible
            if ($container) { $field = Find-Control $container '' $controlType::Edit -Visible }
        }
        if ($field) {
            $field.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue($Path)
        }
        else {
            # The common dialog can omit the editable child in its UIA control tree.
            # Use its English File name accelerator in the en-US GitHub runner.
            [Windows.Forms.Clipboard]::SetText($Path)
            [Windows.Forms.SendKeys]::SendWait('%n')
            [Windows.Forms.SendKeys]::SendWait('^a')
            [Windows.Forms.SendKeys]::SendWait('^v')
        }
        Confirm-Dialog $handle @('Open','Abrir','Save','Guardar')
        [void](Wait-Until { -not [GuardianDesktopNative]::IsForeground($handle) } 'El selector no confirmó el archivo.')
    }
    finally {
        if ([GuardianDesktopNative]::IsForeground($handle)) { [Windows.Forms.SendKeys]::SendWait('{ESC}') }
    }
}

function Send-AuditConfirmation([string]$Title, [int]$Answer) {
    $handle = Wait-Until { Window-DialogHandle $script:mainHandle } "No apareció la confirmación $Title."
    $dialog = $elementType::FromHandle($handle)
    if ($dialog.Current.Name -ne $Title) { throw "Se esperaba $Title y Windows mostró $($dialog.Current.Name)." }
    [GuardianDesktopNative]::PressDialogCommand($handle, $script:appProcess.Id, $Answer)
}

function Expand-AuditPanel([string]$Name) {
    $panel = Assert-Visible $script:main $Name
    $panel.GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
}

function Scroll-AuditSettingsToEnd {
    $navigation = Wait-Until { Find-Control $script:main '' $controlType::Tab 'Navigation' -Visible } 'No se encontró la navegación.'
    $tab = Assert-Visible $navigation 'Configuración' $controlType::TabItem
    $children = $tab.FindAll($scope::Descendants, [Windows.Automation.Condition]::TrueCondition)
    foreach ($element in $children) {
        $scroll = $null
        if ($element.TryGetCurrentPattern([Windows.Automation.ScrollPattern]::Pattern, [ref]$scroll) -and $scroll.Current.VerticallyScrollable) {
            $scroll.SetScrollPercent([Windows.Automation.ScrollPattern]::NoScroll, 100.0)
            return
        }
    }
    throw 'La vista no expuso su desplazamiento vertical.'
}

function Set-EtwDuringAudit([string]$State) {
    Open-Section 'Configuración'
    Scroll-AuditSettingsToEnd
    Toggle-Ui $script:main 'Activar ETW para disco y red de aplicaciones vigiladas' $State
    Press-UiButton $script:main 'Guardar configuración'
    [void](Wait-Until { Find-Cell $script:main 'Configuración guardada.' } 'Guardian no confirmó la configuración.')
}

function Measure-DisplayCoverage {
    $available = [GuardianDesktopNative]::AvailableResolutions()
    $initial = [Windows.Forms.Screen]::PrimaryScreen.Bounds
    $tested = [Collections.Generic.List[object]]::new()
    try {
        foreach ($size in '1024x768','1280x720','1920x1080','2560x1440','3840x2160') {
            $width, $height = $size.Split('x')
            if ($size -notin $available -or -not [GuardianDesktopNative]::SetResolution($width, $height)) {
                $tested.Add([pscustomobject]@{ resolucion=$size; dpi=$null; estado='PENDIENTE'; detalle='Modo rechazado o ausente en este adaptador.' })
                continue
            }
            [GuardianDesktopNative]::Show($script:mainHandle, 3)
            Focus-Window $script:mainHandle
            Open-Section 'Panel principal'
            Start-Sleep -Milliseconds 400
            $actual = [Windows.Forms.Screen]::PrimaryScreen.Bounds
            if ($actual.Width -ne [int]$width -or $actual.Height -ne [int]$height) {
                $tested.Add([pscustomobject]@{ resolucion=$size; dpi=$null; estado='PENDIENTE'; detalle="Windows renderizó $($actual.Width)x$($actual.Height)." })
                continue
            }
            $dpi = [GuardianDesktopNative]::GetDpiForWindow($script:mainHandle)
            [void](Save-Png $script:main "21-panel-$size")
            Open-Section 'Configuración'
            [void](Assert-Visible $script:main 'Usar Liquid Glass Light' $controlType::CheckBox)
            [void](Save-Png $script:main "22-configuracion-$size")
            $tested.Add([pscustomobject]@{ resolucion=$size; dpi=$dpi; estado='PASA'; detalle='Panel y Configuración renderizados.' })
        }
    }
    finally {
        [void][GuardianDesktopNative]::SetResolution($initial.Width, $initial.Height)
        $tested | Export-Csv -Encoding UTF8 -NoTypeInformation (Join-Path $OutputDirectory 'resoluciones.csv')
    }
    $tested | ForEach-Object { "$($_.resolucion) $($_.estado) DPI $($_.dpi)." }
}

function Invoke-ExtraDesktopAudit {
    Run-Case 'Propiedades del proceso con SHA-256 real' {
        Open-Section 'Procesos'
        Set-Filter $script:main 'Buscar por nombre, PID o ruta' ([string]$script:appProcess.Id)
        $own = Wait-Until {
            $grid = Find-Control $script:main '' $controlType::DataGrid -Visible
            if ($grid) { Find-Cell $grid 'GuardianPCPro' }
        } 'La tabla no mostró Guardian.'
        Select-GridRow $own
        Press-UiButton $script:main 'Propiedades y SHA-256'
        $digest = (Get-FileHash -LiteralPath (Join-Path $Portable 'GuardianPCPro.exe') -Algorithm SHA256).Hash
        [void](Wait-Until { Find-Cell $script:main $digest } 'No se mostró el SHA-256 del archivo ejecutado.')
        [void](Save-Png $script:main '14-proceso-propiedades')
    }
    Run-Case 'Accesos remotos, eventos y sesiones visibles' {
        Open-Section 'Accesos remotos'
        Press-UiButton $script:main 'Consultar eventos'
        Press-UiButton $script:main 'Actualizar sesiones activas'
        [void](Wait-Until { Find-Cell $script:main 'visibles' } 'No apareció el resultado de sesiones.')
        [void](Save-Png $script:main '15-accesos-remotos')
    }
    Run-Case 'Consulta de cámara y micrófono' {
        Open-Section 'Privacidad'
        Press-UiButton $script:main 'Consultar políticas'
        [void](Wait-Until { Find-Cell $script:main 'Micrófono' } 'La consulta no devolvió la fila del micrófono.')
        [void](Save-Png $script:main '16-privacidad')
    }
    Run-Case 'Inicio automático, servicios y tareas' {
        Open-Section 'Inicio automático'
        Press-UiButton $script:main 'Consultar entradas'
        [void](Save-Png $script:main '17-inicio-automatico')
        Press-UiButton $script:main 'Consultar servicios y tareas'
        Open-Detail 'Servicios y tareas'
        [void](Wait-Until {
            Find-Control $script:main '' $controlType::DataItem -Visible
        } 'No se observaron filas de servicios o tareas.' 30)
        [void](Save-Png $script:main '18-servicios-tareas')
    }
    Run-Case 'Consentimiento y revocación de auditoría sobre la carpeta sintética' {
        Open-Section 'Monitor de archivos'
        Open-Detail 'Auditoría en directo'
        $folder = Wait-Until { Find-Cell $script:main 'GuardianFixture-Cloud' } 'El ámbito sintético no se mostró.'
        $item = $folder
        $walker = [Windows.Automation.TreeWalker]::RawViewWalker
        while ($item -and $item.Current.ControlType -ne $controlType::ListItem) { $item = $walker.GetParent($item) }
        if (-not $item) { throw 'La lista de carpetas no expuso el ámbito seleccionado.' }
        $item.GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select()
        Press-UiButton $script:main 'Autorizar en directo'
        Send-AuditConfirmation 'Confirmar ámbito de auditoría' 6
        [void](Wait-Until { Find-Cell $script:main 'Carpetas autorizadas: 1.' } 'La autorización no se mostró.')
        try {
            Press-UiButton $script:main 'Consultar lecturas'
            Open-Detail 'Lecturas consultadas'
            [void](Wait-Until { Find-Cell $script:main 'coincidencias.' } 'No se mostró el resultado de consulta.')
        }
        finally {
            Press-UiButton $script:main 'Revocar autorización'
            Send-AuditConfirmation 'Confirmar ámbito de auditoría' 6
            Open-Detail 'Auditoría en directo'
            [void](Wait-Until { Find-Cell $script:main 'Carpetas autorizadas: 0.' } 'La revocación no se mostró.')
        }
        'Guardian consultó el canal local bajo consentimiento explícito. Windows conserva su SACL y sus políticas.'
    }
    Run-Case 'YARA local con patrón y documento inocuos' {
        if (-not $env:GUARDIAN_YARA_FIXTURE) { throw 'El runner no preparó el motor oficial de prueba.' }
        $rules = Join-Path $fixture 'guardian-fixture.yar'
        $document = Join-Path $fixture 'guardian-yara-document.txt'
        Set-Content -LiteralPath $rules -Encoding Ascii -Value 'rule GuardianAuditFixture { strings: $a = "GUARDIAN_AUDIT_SYNTHETIC" condition: $a }'
        Set-Content -LiteralPath $document -Encoding Ascii -Value 'GUARDIAN_AUDIT_SYNTHETIC'
        Open-Section 'Detección de amenazas'
        Press-UiButton $script:main 'Consultar registro'
        Press-UiButton $script:main 'Actualizar estado antivirus'
        Expand-AuditPanel 'Análisis YARA local opcional'
        Press-UiButton $script:main 'Elegir motor'
        Set-LocalFileDialog $env:GUARDIAN_YARA_FIXTURE
        Press-UiButton $script:main 'Elegir reglas'
        Set-LocalFileDialog $rules
        Set-Filter $script:main 'SHA-256 del motor YARA' $env:GUARDIAN_YARA_SHA256
        Press-UiButton $script:main 'Elegir archivo y analizar'
        Set-LocalFileDialog $document
        Send-AuditConfirmation 'Confirmar análisis YARA' 6
        try {
            [void](Wait-Until { Find-Cell $script:main 'GuardianAuditFixture' } 'El resultado no incluyó la coincidencia.' 24)
        }
        catch {
            $names = @($script:main.FindAll($scope::Descendants, [Windows.Automation.PropertyCondition]::new(
                $elementType::ControlTypeProperty, $controlType::Text)) |
                Where-Object { -not $_.Current.IsOffscreen } | ForEach-Object { $_.Current.Name })
            if ([GuardianDesktopNative]::IsForeground($script:mainHandle)) { [void](Save-Png $script:main '23-yara-error-observado') }
            throw ('Evaluación YARA sin confirmar. Texto visible: ' + ($names -join ' | '))
        }
        [void](Save-Png $script:main '23-yara-resultado')
    }
    Run-Case 'Historial con filtro, exportación JSON y cancelación' {
        Open-Section 'Historial'
        Set-Filter $script:main 'Buscar por aplicación o actividad' 'Renombrado'
        Press-UiButton $script:main 'Filtrar'
        [void](Wait-Until { Find-Cell $script:main 'Renombrado' } 'No apareció el registro sintético.')
        $file = Join-Path $env:RUNNER_TEMP 'historial-auditoria.json'
        Press-UiButton $script:main 'Exportar'
        Set-LocalFileDialog $file
        [void](Wait-Until { Test-Path -LiteralPath $file } 'No se escribió el historial exportado.')
        $entries = ConvertFrom-Json -InputObject (Get-Content -LiteralPath $file -Raw)
        $wrong = @($entries | Where-Object { $_.Title -ne 'Renombrado' })
        if (-not $entries -or $wrong.Count) {
            throw "La exportación devolvió $(@($entries).Count) registros y $($wrong.Count) fuera del filtro."
        }
        Press-UiButton $script:main 'Eliminar historial'
        Send-AuditConfirmation 'Eliminar historial' 7
        [void](Wait-Until { -not (Window-DialogHandle $script:mainHandle) } 'La confirmación no se cerró.')
        [void](Wait-Until { Find-Cell $script:main 'Renombrado' } 'Cancelar la eliminación no conservó el historial.')
        [void](Save-Png $script:main '19-historial')
    }
    Run-Case 'Integridad de una copia local con cambio inofensivo' {
        $copyDirectory = Join-Path $env:RUNNER_TEMP 'Guardian-integridad-auditoria'
        [void](New-Item -ItemType Directory -Path $copyDirectory -Force)
        $copy = Join-Path $copyDirectory 'Guardian-fixture-integridad.exe'
        Copy-Item -LiteralPath (Join-Path $Portable 'GuardianPCPro.exe') -Destination $copy
        Open-Section 'Aplicaciones vigiladas'
        Press-UiButton $script:main 'Añadir ejecutable'
        Set-LocalFileDialog $copy
        $found = Wait-Until {
            $tables = $script:main.FindAll($scope::Descendants, [Windows.Automation.PropertyCondition]::new(
                $elementType::ControlTypeProperty, $controlType::DataGrid))
            foreach ($table in $tables) {
                if (-not $table.Current.IsOffscreen -and ($cell = Find-Cell $table 'Guardian-fixture-integridad.exe')) {
                    return $cell
                }
            }
        } 'La aplicación de integridad no apareció.'
        Select-GridRow $found
        Expand-AuditPanel 'Ficha de la aplicación seleccionada'
        $panel = Assert-Visible $script:main 'Ficha de la aplicación seleccionada'
        $inner = Assert-Visible $panel 'Historial' $controlType::TabItem
        $inner.GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select()
        Press-UiButton $script:main 'Registrar referencia SHA-256'
        Send-AuditConfirmation 'Confirmar referencia de integridad' 6
        [void](Wait-Until { Find-Cell $script:main 'Referencia registrada para Guardian-fixture-integridad.exe' } 'No se guardó la referencia.')
        Add-Content -LiteralPath $copy -Encoding Ascii -Value 'guardian-audit-fixture'
        Open-Section 'Historial'
        Set-Filter $script:main 'Buscar por aplicación o actividad' 'Cambio de integridad'
        Press-UiButton $script:main 'Filtrar'
        [void](Wait-Until { Find-Cell $script:main 'Cambio de integridad' } 'No se observó la alerta de integridad en dos lecturas.' 96)
        [void](Save-Png $script:main '24-integridad')
        'La copia modificada no se ejecutó. Se observó la alerta de revisión.'
    }
    Run-Case 'Pantalla de rendimiento con gráficas' {
        Open-Section 'Rendimiento'
        [void](Assert-Visible $script:main 'Rendimiento' $controlType::Text)
        [void](Save-Png $script:main '20-rendimiento')
    }
    Run-Case 'Diagnóstico JSON local sin los datos de prueba' {
        Open-Section 'Diagnóstico de sensores'
        Press-UiButton $script:main 'Comprobar este equipo'
        $file = Join-Path $env:RUNNER_TEMP 'diagnostico-auditoria.json'
        Press-UiButton $script:main 'Exportar diagnóstico'
        Set-LocalFileDialog $file
        [void](Wait-Until { Test-Path -LiteralPath $file } 'No se escribió el informe local.')
        $json = Get-Content -LiteralPath $file -Raw
        [void]($json | ConvertFrom-Json)
        if ($json.Contains($fixture) -or $json -match 'GuardianFixture-Cloud|127\.0\.0\.1|muestra\.prueba') {
            throw 'El informe mostró metadatos del ámbito de prueba.'
        }
    }
    Run-Case 'Respaldo local e integridad de SQLite después de compactar' {
        Open-Section 'Diagnóstico de sensores'
        $file = Join-Path $env:RUNNER_TEMP 'auditoria.guardian-backup'
        Press-UiButton $script:main 'Crear respaldo local'
        Set-LocalFileDialog $file
        [void](Wait-Until { Find-Cell $script:main 'Respaldo creado.' } 'Guardian no informó el respaldo.')
        $check = & python -c "import sqlite3,sys; print(sqlite3.connect(sys.argv[1]).execute('PRAGMA quick_check').fetchone()[0])" $file
        if ($LASTEXITCODE -or $check -ne 'ok') { throw 'El respaldo no pasó quick_check.' }
        Press-UiButton $script:main 'Pausar'
        [void](Assert-Visible $script:main 'Reanudar' $controlType::Button)
        try {
            Press-UiButton $script:main 'Compactar SQLite'
            Send-AuditConfirmation 'Compactar base local' 1
            [void](Wait-Until { Find-Cell $script:main 'Compactación terminada.' } 'SQLite no notificó la compactación.')
            Press-UiButton $script:main 'Comprobar este equipo'
            [void](Wait-Until { Find-Cell $script:main 'quick_check completado' } 'Faltó la verificación posterior a compactar.')
        }
        finally {
            if (Find-Control $script:main 'Reanudar' $controlType::Button -Visible) { Press-UiButton $script:main 'Reanudar' }
        }
        'Se comprobó el respaldo con SQLite. El archivo de prueba no forma parte del artefacto.'
    }
    Run-Case 'Informe local de una aplicación observada' {
        Open-Section 'Aplicaciones vigiladas'
        $row = Wait-Until {
            $grids = $script:main.FindAll($scope::Descendants, [Windows.Automation.PropertyCondition]::new(
                $elementType::ControlTypeProperty, $controlType::DataGrid))
            foreach ($grid in $grids) {
                if (-not $grid.Current.IsOffscreen -and ($cell = Find-Cell $grid 'GuardianPCPro.exe')) { return $cell }
            }
        } 'La aplicación de prueba no apareció en la tabla.'
        Select-GridRow $row
        $file = Join-Path $env:RUNNER_TEMP 'resumen-aplicacion-guardian.txt'
        Press-UiButton $script:main 'Exportar informe local'
        Set-LocalFileDialog $file
        [void](Wait-Until { Find-Cell $script:main 'Informe guardado en el equipo.' } 'El informe no se completó.')
        $report = Get-Content -LiteralPath $file -Raw -Encoding UTF8
        if ($report -notmatch 'INFORME LOCAL DE ACTIVIDAD' -or
            $report -notmatch 'GuardianPCPro.exe' -or
            $report -match '127\.0\.0\.1|GuardianFixture-Cloud' -or
            $report -notmatch '\d{4}-\d\d-\d\d \d\d:\d\d:\d\d Z \| \d|\| \d+\.\d+ \|') {
            throw 'El informe no mostró muestras verificables o incluyó datos del ámbito.'
        }
        'Se confirmó un informe con muestras y cobertura sin rutas ni direcciones de prueba.'
    }
    Run-Case 'Ocultar a bandeja y reactivar mediante el protocolo local' {
        Press-UiButton $script:main 'Minimizar a bandeja'
        [void](Wait-Until { -not (Find-Window 'Guardian PC Pro') } 'La ventana no se ocultó a bandeja.')
        $activation = Start-Process -FilePath (Join-Path $Portable 'GuardianPCPro.exe') -WorkingDirectory $Portable -ArgumentList 'guardianpcpro-local://sensores' -PassThru
        if (-not $activation.WaitForExit(6000)) { throw 'La instancia secundaria no terminó.' }
        $script:main = Wait-Until { Find-Window 'Guardian PC Pro' } 'La instancia activa no se restauró.'
        [void](Assert-Visible $script:main 'Comprobar este equipo' $controlType::Button)
        if ((Get-Handle $script:main) -ne $script:mainHandle) { throw 'La activación cambió la ventana de origen.' }
        'El proceso original reapareció en Diagnóstico. El clic en el centro de notificaciones requiere otra prueba.'
    }
    Run-Case 'Guardar, releer y desactivar la referencia TCP de una aplicación' {
        Open-Section 'Aplicaciones vigiladas'
        $row = Wait-Until {
            $tables = $script:main.FindAll($scope::Descendants, [Windows.Automation.PropertyCondition]::new(
                $elementType::ControlTypeProperty, $controlType::DataGrid))
            foreach ($table in $tables) {
                if (-not $table.Current.IsOffscreen -and ($cell = Find-Cell $table 'GuardianPCPro.exe')) { return $cell }
            }
        } 'La lista no mostró la aplicación vigilada.'
        Select-GridRow $row
        Expand-AuditPanel 'Ficha de la aplicación seleccionada'
        Open-Detail 'Conexiones'
        Expand-AuditPanel 'Referencia de destinos habituales'
        $scrollElement = Wait-Until {
            Find-Control $script:main '' $null 'AppConnectionScroll' -Visible
        } 'No se encontró el desplazamiento del editor.'
        $scroll = $scrollElement.GetCurrentPattern([Windows.Automation.ScrollPattern]::Pattern)
        [void](Wait-Until { $scroll.Current.VerticallyScrollable } 'No se pudo desplazar la ficha con la referencia expandida.')
        $scroll.SetScrollPercent([Windows.Automation.ScrollPattern]::NoScroll, 29.0)
        Press-UiButton $script:main 'Cargar referencia'
        [void](Wait-Until { Find-Cell $script:main 'Cada línea contiene una IP y su puerto' } 'El estado de la referencia no quedó visible.')
        $fieldName = 'Destinos habituales. Una dirección IP y puerto por línea'
        Set-Filter $script:main $fieldName '198.51.100.2:443'
        Press-UiButton $script:main 'Guardar referencia'
        [void](Wait-Until { Find-Cell $script:main '1 destino en la referencia' } 'Guardian no guardó el destino sintético.')
        Set-Filter $script:main $fieldName ''
        Press-UiButton $script:main 'Cargar referencia'
        $input = Assert-Visible $script:main $fieldName $controlType::Edit
        $value = $input.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern)
        [void](Wait-Until { $value.Current.Value -eq '198.51.100.2:443' } 'El destino guardado no volvió a cargar.')
        [void](Save-Png $script:main '26-referencia-tcp')
        Set-Filter $script:main $fieldName ''
        Press-UiButton $script:main 'Guardar referencia'
        [void](Wait-Until { Find-Cell $script:main 'Referencia desactivada' } 'La referencia no se desactivó.')
        'El destino es de documentación. Se guardó solo como texto, sin abrir conexiones.'
    }
    Run-Case 'Activar y desactivar ETW de una aplicación vigilada desde la interfaz' {
        try {
            Set-EtwDuringAudit 'On'
            Open-Section 'Diagnóstico de sensores'
            Open-Detail 'Fuentes'
            [void](Wait-Until { Find-Cell $script:main 'ETW activo' } 'No se acreditó la sesión ETW de Guardian desde la interfaz.' 20)
            [void](Save-Png $script:main '25-etw-activo')
        }
        finally {
            Set-EtwDuringAudit 'Off'
            Open-Section 'Diagnóstico de sensores'
            Open-Detail 'Fuentes'
            [void](Wait-Until { Find-Cell $script:main 'ETW desactivado.' } 'La interfaz no acreditó la detención de ETW.' 20)
        }
        'Se confirmó el inicio y la detención sin cambiar la política del equipo.'
    }
    Run-Case 'Bloqueo saliente de un archivo de prueba y reversión confirmada' {
        $executable = Join-Path $env:RUNNER_TEMP 'Guardian-Audit-Firewall-Fixture.exe'
        Copy-Item -LiteralPath (Join-Path $Portable 'GuardianPCPro.exe') -Destination $executable
        $hash = [Security.Cryptography.SHA256]::Create()
        try {
            $digest = [BitConverter]::ToString($hash.ComputeHash([Text.Encoding]::UTF8.GetBytes($executable.ToUpperInvariant()))).Replace('-','')
        }
        finally { $hash.Dispose() }
        $ruleName = "Guardian PC Pro · $digest"
        Open-Section 'Firewall'
        Open-Detail 'Perfiles y bloqueo propio'
        Set-Filter $script:main 'Ruta del ejecutable en el firewall' $executable
        Press-UiButton $script:main 'Consultar bloqueo'
        try {
            [void](Wait-Until { Find-Cell $script:main 'No hay un bloqueo saliente' } 'La consulta inicial no mostró ausencia de bloqueo.')
        }
        catch {
            $text = @($script:main.FindAll($scope::Descendants, [Windows.Automation.PropertyCondition]::new(
                $elementType::ControlTypeProperty, $controlType::Text)) |
                Where-Object { -not $_.Current.IsOffscreen } | ForEach-Object { $_.Current.Name })
            throw ("Consulta de bloqueo incompleta. Texto visible: " + ($text -join ' | '))
        }
        try {
            Press-UiButton $script:main 'Bloquear salida'
            Send-AuditConfirmation 'Confirmar cambio de firewall' 6
            [void](Wait-Until { Find-Cell $script:main 'Bloqueo saliente registrado' } 'No se registró el bloqueo de prueba.')
            $rule = @(Get-NetFirewallRule -DisplayName $ruleName -ErrorAction Stop)
            $program = $rule | Get-NetFirewallApplicationFilter
            if ($rule.Count -ne 1 -or $rule[0].Action -ne 'Block' -or $program.Program -ne $executable) {
                throw 'Windows no informó la regla saliente exclusiva del archivo de prueba.'
            }
            Press-UiButton $script:main 'Revertir bloqueo'
            Send-AuditConfirmation 'Confirmar cambio de firewall' 6
            [void](Wait-Until { Find-Cell $script:main 'ya no tiene un bloqueo' } 'No se confirmó la reversión.')
            if (Get-NetFirewallRule -DisplayName $ruleName -ErrorAction SilentlyContinue) { throw 'La regla de prueba persiste.' }
        }
        finally {
            $remaining = Get-NetFirewallRule -DisplayName $ruleName -ErrorAction SilentlyContinue
            if ($remaining) { $remaining | Remove-NetFirewallRule }
        }
        'Se verificó en Windows y se revirtió una sola regla para una copia que no se ejecutó.'
    }
    Run-Case 'Navegación repetida y cambios de tema' {
        for ($i=0; $i -lt 3; $i++) {
            Open-Section 'Configuración'
            Toggle-Ui $script:main 'Usar Liquid Glass Light' 'On'
            Open-Section 'Procesos'
            Open-Section 'Configuración'
            Toggle-Ui $script:main 'Usar Liquid Glass Light' 'Off'
            Open-Section 'Conexiones de red'
        }
        'Tres ciclos con cambios de tema y tabla.'
    }
    Run-Case 'Resoluciones que expone el adaptador del runner' { Measure-DisplayCoverage }

}
