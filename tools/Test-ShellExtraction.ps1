param([string]$App = (Join-Path $PSScriptRoot '..\app\QingArchive.exe'))

$ErrorActionPreference = 'Stop'
$exe = (Get-Item -LiteralPath $App).FullName
Add-Type -AssemblyName System.IO.Compression.FileSystem
$work = [IO.Directory]::CreateDirectory((Join-Path ([IO.Path]::GetTempPath()) ("QingArchive-" + [guid]::NewGuid())))
try {
    $source = $work.CreateSubdirectory('source')
    [IO.File]::WriteAllText((Join-Path $source.FullName 'sample.txt'), 'shell extraction')
    foreach ($verb in '--here', '--named-folder') {
        $folder = $work.CreateSubdirectory($verb)
        $archive = Join-Path $folder.FullName 'sample archive.v2.zip'
        [IO.Compression.ZipFile]::CreateFromDirectory($source.FullName, $archive)
        $start = [Diagnostics.ProcessStartInfo]::new($exe, ($verb + ' "' + $archive + '"'))
        $start.UseShellExecute = $false
        $process = [Diagnostics.Process]::Start($start)
        try {
            $timer = [Diagnostics.Stopwatch]::StartNew()
            while (!$process.WaitForExit(10)) {
                $process.Refresh()
                if ($process.MainWindowHandle -ne [IntPtr]::Zero) { throw "$verb opened a window" }
                if ($timer.Elapsed.TotalSeconds -gt 30) { throw "$verb failed to exit" }
            }
            if ($process.ExitCode -ne 0) { throw "$verb returned $($process.ExitCode)" }
        } finally {
            if (!$process.HasExited) { $process.Kill(); $process.WaitForExit() }
            $process.Dispose()
        }
        $destination = $folder.FullName
        if ($verb -eq '--named-folder') { $destination = Join-Path $destination 'sample archive.v2' }
        if ([IO.File]::ReadAllText((Join-Path $destination 'sample.txt')) -ne 'shell extraction') {
            throw "$verb produced incorrect file content"
        }
        Write-Output "$verb passed"
    }
} finally {
    if ($work.Parent.FullName -eq [IO.Path]::GetTempPath().TrimEnd('\') -and $work.Name -match '^QingArchive-[0-9a-f-]{36}$') {
        Remove-Item -LiteralPath $work.FullName -Recurse -Force
    }
}
