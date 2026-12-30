# Windows x64, .NET Framework 4.8. Restore missing binary dependencies from NuGet.
$ErrorActionPreference = 'Stop'
Push-Location -LiteralPath $PSScriptRoot
try {
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
    $packages = @(
        'SkiaSharp 4.159.0 lib/net48/SkiaSharp.dll 9731AC7A471B7EA8E12D5E304AA5E7CE16C9DE7DD7A4E043551BDFBAD48F7D59'
        'SkiaSharp.NativeAssets.Win32 4.159.0 runtimes/win-x64/native/libSkiaSharp.dll 9F01058A37F223FD03CE5E25CDF7A7D986EA5421CC6F291DC27520E646138A44'
        'System.Buffers 4.6.1 lib/net462/System.Buffers.dll 2D78D770C9CB997199154AE8C018B9F1D1EFBC86729F7264DDE6DBAD2A12CAC3'
        'System.Memory 4.6.3 lib/net462/System.Memory.dll D5E8E4866F9CFA66F7765660F84B210198893E55335487AFE5EBDA342C0E913D'
        'System.Numerics.Vectors 4.6.1 lib/net462/System.Numerics.Vectors.dll 20C2FA81B8C70D651099D762954F285FD4F942E63B2D7217C145DAB8D4B2F4C9'
        'System.Runtime.CompilerServices.Unsafe 6.1.2 lib/net462/System.Runtime.CompilerServices.Unsafe.dll 08CBD7278B66F1E68425A82D4B97181A4130D93E3DD91831407ABA7212CCDACF'
    )
    foreach ($item in $packages) {
        $id, $version, $entry, $hash = $item.Split(' ')
        $id = $id.ToLowerInvariant()
        $dll = Join-Path $PSScriptRoot ([IO.Path]::GetFileName($entry))
        if (!(Test-Path -LiteralPath $dll)) {
            $temp = [IO.Path]::GetTempFileName()
            try {
                $uri = "https://api.nuget.org/v3-flatcontainer/$id/$version/$id.$version.nupkg"
                Invoke-WebRequest -UseBasicParsing -Uri $uri -OutFile $temp
                $zip = [IO.Compression.ZipFile]::OpenRead($temp)
                try {
                    [IO.Compression.ZipFileExtensions]::ExtractToFile($zip.GetEntry($entry), $dll)
                } finally { $zip.Dispose() }
            } finally { Remove-Item -LiteralPath $temp -ErrorAction SilentlyContinue }
        }
        if ((Get-FileHash -LiteralPath $dll -Algorithm SHA256).Hash -ne $hash) {
            throw "Unexpected dependency hash: $dll"
        }
    }
    $framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
    $metadata = Get-ChildItem -LiteralPath (Join-Path $env:WINDIR 'System32\WinMetadata') -Filter '*.winmd'
    $references = $metadata | ForEach-Object { '/r:' + $_.FullName }
    $options = @(
        '/nologo', '/target:winexe', '/platform:x64', '/optimize+', '/codepage:65001'
        '/out:NaiwaIsland.exe', '/win32icon:naiwa.ico'
        '/resource:naiwa.png,mascot.png', '/resource:standby-eyes.jpg', '/resource:note-standby.jpg'
        '/resource:notice-background.png', '/resource:music-background.png', '/resource:music-standby-eyes.png'
        '/r:System.Net.Http.dll', '/r:System.Management.dll', '/r:System.Runtime.Serialization.dll'
        '/r:System.Web.Extensions.dll', '/r:SkiaSharp.dll', '/r:System.Memory.dll', '/r:System.Buffers.dll'
        '/r:System.Runtime.CompilerServices.Unsafe.dll', '/r:System.Numerics.dll', '/r:System.Numerics.Vectors.dll'
        "/r:$framework\System.Runtime.WindowsRuntime.dll", "/r:$framework\System.Runtime.dll"
        "/r:$framework\System.Runtime.InteropServices.WindowsRuntime.dll"
    )
    & (Join-Path $framework 'csc.exe') @options @references '*.cs'
    if ($LASTEXITCODE -ne 0) { throw "Compilation failed ($LASTEXITCODE)." }
} finally { Pop-Location }
