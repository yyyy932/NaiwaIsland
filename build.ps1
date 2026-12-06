$ErrorActionPreference = 'Stop'
Push-Location -LiteralPath $PSScriptRoot
try {
    $framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
    $metadata = Get-ChildItem -LiteralPath (Join-Path $env:WINDIR 'System32\WinMetadata') -Filter '*.winmd'
    $references = $metadata | ForEach-Object { '/r:' + $_.FullName }
    $options = @(
        '/nologo', '/target:winexe', '/out:NaiwaIsland.exe', '/win32icon:naiwa.ico'
        '/resource:naiwa.png,mascot.png', '/resource:standby-eyes.jpg', '/resource:note-standby.jpg'
        '/resource:notice-background.png', '/resource:music-background.png', '/resource:music-standby-eyes.png'
        '/r:System.Net.Http.dll', '/r:System.Management.dll', '/r:System.Runtime.Serialization.dll'
        "/r:$framework\System.Runtime.WindowsRuntime.dll", "/r:$framework\System.Runtime.dll"
    )
    & (Join-Path $framework 'csc.exe') @options @references '*.cs'
    if ($LASTEXITCODE -ne 0) { throw "Compilation failed ($LASTEXITCODE)." }
}
finally {
    Pop-Location
}
