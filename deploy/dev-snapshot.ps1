# Only for local Windows development. Never run against production.
$secret = Read-Host "Temporärer DevToken" -AsSecureString
$ptr = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secret)
try {
    $token = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($ptr)
    $now = [DateTimeOffset]::UtcNow.ToString("o")
    $body = @{
        capturedAt = $now
        system = @{hostname="dev-example";cpuPercent=22.5;memoryUsedBytes=1073741824;memoryTotalBytes=8589934592;temperatureCelsius=48;diskUsedBytes=8589934592;diskTotalBytes=68719476736;uptimeSeconds=12345}
        monitorSourceAvailable = $true
        monitors = @(@{id="demo";name="Lokaler Testmonitor (synthetisch)";state="up";pingMs=30;uptime24Percent=100;checkedAt=$now})
    } | ConvertTo-Json -Depth 6
    Invoke-RestMethod -Uri "http://127.0.0.1:8081/internal/snapshot" -Method Post -Headers @{Authorization="Bearer $token"} -ContentType "application/json" -Body $body
} finally {
    [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($ptr)
    Remove-Variable token -ErrorAction SilentlyContinue
}
