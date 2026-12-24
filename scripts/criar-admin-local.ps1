# Provisiona somente no Compose local. O servico migrate tambem aplica as migracoes.
$ErrorActionPreference = 'Stop'
Push-Location (Join-Path $PSScriptRoot '..')
$previous = $env:BootstrapAdmin__Password
try {
    docker compose -f compose.yaml config --quiet
    if ($LASTEXITCODE -ne 0) { throw 'Confira o .env local e POSTGRES_PASSWORD.' }
    $secret = Read-Host 'Nova senha (12 ou mais caracteres, maiuscula, minuscula, numero e simbolo)' -AsSecureString
    if ($secret.Length -lt 12) { throw 'A senha deve ter pelo menos 12 caracteres.' }
    $env:BootstrapAdmin__Password = [System.Net.NetworkCredential]::new('', $secret).Password
    docker compose -f compose.yaml run --rm --build -e BootstrapAdmin__Password -e BootstrapAdmin__Email=rodrigotabaldi01@gmail.com migrate
    if ($LASTEXITCODE -ne 0) { throw 'Falha no provisionamento. Confira a mensagem da migracao.' }
} finally {
    $env:BootstrapAdmin__Password = $previous
    if ($secret) { $secret.Dispose() }
    Pop-Location
}
