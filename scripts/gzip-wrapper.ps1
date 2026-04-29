<#
Tiny helper: reads stdin and writes gzip-compressed bytes to -Output file.
PowerShell has no built-in pipe-to-gzip, so this wraps .NET GZipStream.
Used by backup-db.ps1.
#>
param([Parameter(Mandatory=$true)][string]$Output)

$ErrorActionPreference = 'Stop'

$input = [Console]::OpenStandardInput()
$outStream = [System.IO.File]::Create($Output)
$gzip = New-Object System.IO.Compression.GZipStream($outStream, [System.IO.Compression.CompressionMode]::Compress)

$buf = New-Object byte[] 65536
try {
    while (($n = $input.Read($buf, 0, $buf.Length)) -gt 0) {
        $gzip.Write($buf, 0, $n)
    }
}
finally {
    $gzip.Dispose()
    $outStream.Dispose()
}
