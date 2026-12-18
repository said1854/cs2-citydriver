# Fails if the mod's source or built DLL can reach the network, files, the registry or other programs,
# loads code at run time, or contains folder paths or the user name of the build machine.
# A text scan, so it catches ordinary use; it is not a substitute for reading the code.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$problems = @()

$source = 'System\.Net|System\.IO\b|UnityEngine\.Networking|UnityWebRequest|HttpClient|WebClient|Socket|' +
          'Process\.Start|ProcessStartInfo|DllImport|Assembly\.Load|Microsoft\.Win32|BinaryFormatter|' +
          'Environment\.|File\.(Read|Write|Open|Delete|Copy|Move)|Directory\.|Convert\.FromBase64|Application\.OpenURL'
Get-ChildItem "$root\src" -Recurse -Filter *.cs | Where-Object FullName -notmatch '\\(bin|obj)\\' |
    Select-String -Pattern $source | ForEach-Object { $problems += "source $($_.Filename):$($_.LineNumber): $($_.Line.Trim())" }

$dll = Join-Path $root 'build\CityDriver.dll'
if (-not (Test-Path $dll)) { throw 'Build first: tools\build.ps1' }
$bytes = [IO.File]::ReadAllBytes($dll)
$text = [Text.Encoding]::UTF8.GetString($bytes) + [Text.Encoding]::Unicode.GetString($bytes)
$binary = 'System\.Net|UnityWebRequest|HttpClient|WebClient|Socket|ProcessStartInfo|DllImportAttribute|' +
          'Microsoft\.Win32|BinaryFormatter|OpenURL|https?://|[A-Za-z]:\\|\\Users\\|' + [regex]::Escape($env:USERNAME)
[regex]::Matches($text, $binary, 'IgnoreCase') | ForEach-Object Value | Sort-Object -Unique |
    ForEach-Object { $problems += "DLL contains: $_" }

# Nothing that will be committed may name this user or machine.
$personal = @($env:USERNAME, $env:COMPUTERNAME, (git config --global user.email), (git config --global user.name)) |
    Where-Object { $_ } | ForEach-Object { [regex]::Escape($_) }
$personal += '[A-Za-z]:\\Users\\'
Push-Location $root
try {
    git ls-files --cached --others --exclude-standard | ForEach-Object {
        $lines = Get-Content -LiteralPath $_
        # The licence's copyright line names its holder on purpose.
        if ($_ -eq 'LICENSE') { $lines = $lines | Where-Object { $_ -notmatch '^Copyright \(c\) ' } }
        if ($lines -match ($personal -join '|')) { $problems += "file names this user or machine: $_" }
    }
} finally { Pop-Location }

if ($problems) { $problems; throw "Security check failed ($($problems.Count))" }
"Security check passed: $((Get-Item $dll).Length) byte DLL, SHA-256 $((Get-FileHash $dll).Hash)"
