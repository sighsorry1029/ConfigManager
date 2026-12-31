# Private to this repository's test runners. Never clean an input directory.
function New-ValheimTestWorkspace {
    param([ValidatePattern('^[a-zA-Z0-9_.-]+$')][string]$Prefix, [switch]$KeepArtifacts)

    $parent = (Get-Item -LiteralPath ([IO.Path]::GetTempPath()) -Force).FullName
    $name = $Prefix + [guid]::NewGuid().ToString('N')
    $path = Join-Path $parent $name
    $null = New-Item -ItemType Directory -Path $path -ErrorAction Stop
    $marker = Join-Path $path '.mono-running'
    $lock = [IO.File]::Open($marker, 'CreateNew', 'Write', 'Read')
    try {
        if ($KeepArtifacts) {
            $null = New-Item -ItemType File -Path (Join-Path $path '.keep-artifacts') -ErrorAction Stop
        }
        [pscustomobject]@{
            Path = $path; Parent = $parent; Name = $name; Lock = $lock
            Keep = [bool]$KeepArtifacts; Busy = $false; Failure = 'Test interrupted.'
        }
    } catch {
        $lock.Dispose()
        throw
    }
}

function Close-ValheimTestWorkspace {
    param($Run)
    $ErrorActionPreference = 'Stop'
    if (!$Run) { return }
    try {
        $root = Get-Item -LiteralPath $Run.Path -Force
        if (!$root.PSIsContainer -or $root.Name -ne $Run.Name -or
            $root.Parent.FullName.TrimEnd('\','/') -ne $Run.Parent.TrimEnd('\','/') -or
            ($root.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw 'Unexpected test directory.'
        }
        if ($Run.Busy) { throw 'Test process exit was not confirmed.' }
        $keep = $Run.Keep -or (Test-Path -LiteralPath (Join-Path $Run.Path '.keep-artifacts'))
        if ($keep) {
            Write-Host "Test artifacts retained: $($Run.Path)"
        } else {
            # Inspect every entry before deleting anything. Reject unknown links and junctions.
            $dirs = [Collections.Generic.List[IO.DirectoryInfo]]::new()
            $files = [Collections.Generic.List[IO.FileInfo]]::new()
            $dirs.Add($root)
            for ($i = 0; $i -lt $dirs.Count; $i++) {
                foreach ($entry in $dirs[$i].EnumerateFileSystemInfos()) {
                    if ($entry.Attributes -band [IO.FileAttributes]::ReparsePoint) {
                        throw "Unexpected link $($entry.FullName)"
                    }
                    if ($entry -is [IO.DirectoryInfo]) { $dirs.Add($entry) }
                    else { $files.Add($entry) }
                }
            }
            if ($Run.Failure) {
                $reason = [string]$Run.Failure
                $null = New-Item -ItemType File -Path (Join-Path $Run.Path 'failure.txt') -Value $reason.Substring(0,[Math]::Min(65536,$reason.Length))
                Write-Host "Test diagnostics retained: $($Run.Path)"
            }
            foreach ($file in $files) {
                if ($file.FullName -eq $Run.Lock.Name) { continue }
                if ($Run.Failure -and $file.DirectoryName -eq $Run.Path -and
                    $file.Name -match '^(?:(?:\d+\.)?(?:stdout|stderr)\.txt|Player\.log|motion\.log|trials-[\w-]+\.txt|UnitySmokeResult\.txt)$') {
                    if ($file.Length -le 1MB) { continue }
                    $source = $file.OpenRead()
                    try {
                        $null = $source.Seek(-1MB, [IO.SeekOrigin]::End)
                        $tail = [IO.File]::Open(($file.FullName + '.tail.txt'), 'CreateNew', 'Write', 'None')
                        try { $source.CopyTo($tail) } finally { $tail.Dispose() }
                    } finally { $source.Dispose() }
                }
                $file.Delete()
            }
            for ($i = $dirs.Count - 1; $i -gt 0; $i--) { $dirs[$i].Delete($false) }
        }
        $Run.Lock.Dispose()
        [IO.File]::Delete($Run.Lock.Name)
        if (!$keep -and !$Run.Failure) { $root.Delete($false) }
    } catch {
        Write-Warning "Cleanup incomplete in $($Run.Path). $($_.Exception.Message)"
    } finally {
        $Run.Lock.Dispose()
    }
}
