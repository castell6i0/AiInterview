[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$projectDirectory = Join-Path $PSScriptRoot 'src\AiInterview.Web'
. (Join-Path $PSScriptRoot 'SecretStore.ps1')
$localPath = Get-InterviewSecretsPath
$basePath = Join-Path $projectDirectory 'appsettings.json'

function ConvertTo-ConfigMap {
    param([AllowNull()][object]$Value)
    if ($null -eq $Value) { return $null }
    if ($Value -is [System.Collections.IDictionary]) {
        $result = @{}
        foreach ($key in $Value.Keys) { $result[$key] = ConvertTo-ConfigMap $Value[$key] }
        return $result
    }
    if ($Value -is [pscustomobject]) {
        $result = @{}
        foreach ($property in $Value.PSObject.Properties) { $result[$property.Name] = ConvertTo-ConfigMap $property.Value }
        return $result
    }
    if ($Value -is [System.Collections.IEnumerable] -and $Value -isnot [string]) {
        $result = @()
        foreach ($item in $Value) { $result += ,(ConvertTo-ConfigMap $item) }
        return ,$result
    }
    return $Value
}

function Read-ConfigMap {
    param([string]$Path)
    if (-not (Test-Path -LiteralPath $Path)) { return @{} }
    try { $parsed = Get-Content -LiteralPath $Path -Raw -Encoding UTF8 | ConvertFrom-Json }
    catch { throw "Tep JSON khong hop le: $Path. Giu nguyen tep, sua loi JSON roi chay lai." }
    $result = ConvertTo-ConfigMap $parsed
    if ($result -is [System.Collections.IDictionary]) { $result = Expand-InterviewSecretKeys $result }
    if ($result -isnot [System.Collections.IDictionary]) { throw "Cau hinh phai la mot JSON object: $Path" }
    return $result
}

function Ensure-ConfigSection {
    param([hashtable]$Config, [string]$Name)
    if (-not $Config.ContainsKey($Name)) { $Config[$Name] = @{} }
    if ($Config[$Name] -isnot [System.Collections.IDictionary]) { throw "Muc '$Name' phai la JSON object. Tep cu chua bi thay doi." }
}

function Get-ConfigList {
    param([AllowNull()][object]$Value)
    if ($Value -is [System.Collections.IDictionary]) { return @($Value.Keys | Sort-Object { [int]$_ } | ForEach-Object { $Value[$_] }) }
    return @($Value | Where-Object { $null -ne $_ })
}

function Reveal-ForLocalSave {
    param([System.Security.SecureString]$Value)
    $pointer = [IntPtr]::Zero
    try {
        $pointer = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($Value)
        return [Runtime.InteropServices.Marshal]::PtrToStringBSTR($pointer)
    }
    finally {
        if ($pointer -ne [IntPtr]::Zero) { [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($pointer) }
    }
}

$localExisted = [IO.File]::Exists($localPath)
$originalBytes = if ($localExisted) { [IO.File]::ReadAllBytes($localPath) } else { $null }
$localConfig = Read-ConfigMap $localPath
$baseConfig = Read-ConfigMap $basePath
Write-Host 'Cau hinh AiInterview tren may nay. Enter de giu gia tri cu.'
Write-Host 'Key, mat khau va connection string khong duoc hien thi khi nhap.'
Write-Host 'Tep user-secrets (ngoai source code) chi dung cuc bo, da duoc loai khoi Git. Khong gui tep nay cho nguoi khac.'
Write-Host 'Luu vao user-secrets; bien moi truong neu da dat se uu tien hon. Khong chia se thu muc UserSecrets.'

$currentProvider = 'Gemini'
foreach ($sourceConfig in @($baseConfig, $localConfig)) {
    if ($sourceConfig.ContainsKey('AI') -and $sourceConfig['AI'] -is [System.Collections.IDictionary] -and $sourceConfig['AI'].ContainsKey('Provider')) {
        $currentProvider = [string]$sourceConfig['AI']['Provider']
    }
}
$providerInput = Read-Host "Nha cung cap AI: Gemini hoac OpenAI [$currentProvider] (Enter = giu nguyen)"
$provider = if ([string]::IsNullOrWhiteSpace($providerInput)) { $currentProvider } else { $providerInput.Trim() }
if ($provider -ieq 'Gemini') { $provider = 'Gemini' }
elseif ($provider -ieq 'OpenAI') { $provider = 'OpenAI' }
else { throw 'Nha cung cap phai la Gemini hoac OpenAI. Tep cu chua bi thay doi.' }
Write-Host "Dang cau hinh $provider. Key cua nha cung cap khac van duoc giu nguyen."
$apiKeyInput = Read-Host "$provider API key (Enter = giu nguyen key cua $provider)" -AsSecureString
$demoPasswordInput = Read-Host 'Mat khau mau: >=10 ky tu, hoa/thuong/so/ky tu dac biet (Enter = giu nguyen)' -AsSecureString
$connectionInput = Read-Host 'Connection string SQL Server (Enter = giu nguyen, mac dinh LocalDB)' -AsSecureString
$currentModel = if ($provider -eq 'OpenAI') { 'gpt-4.1-mini' } else { 'gemini-3.1-flash-lite' }
foreach ($sourceConfig in @($baseConfig, $localConfig)) {
    if ($sourceConfig.ContainsKey($provider) -and $sourceConfig[$provider] -is [System.Collections.IDictionary] -and $sourceConfig[$provider].ContainsKey('Model')) {
        $currentModel = [string]$sourceConfig[$provider]['Model']
    }
}
$modelInput = Read-Host "Model $provider [$currentModel] (Enter = giu nguyen)"

$currentChain = @()
foreach ($sourceConfig in @($baseConfig, $localConfig)) {
    if ($sourceConfig.ContainsKey('AI') -and $sourceConfig['AI'] -is [System.Collections.IDictionary] -and $sourceConfig['AI'].ContainsKey('Providers')) {
        $currentChain = @(Get-ConfigList $sourceConfig['AI']['Providers'])
    }
}
$chainText = if ($currentChain.Count -gt 0) { $currentChain -join ',' } else { 'tat' }
$chainInput = Read-Host "Chuoi AI du phong theo thu tu, vd Gemini,Groq,OpenAI [$chainText] (Enter = giu nguyen, - = tat)"
$chain = if ([string]::IsNullOrWhiteSpace($chainInput)) { $currentChain }
    elseif ($chainInput.Trim() -eq '-') { @() }
    else { @($chainInput.Split(',') | ForEach-Object { $_.Trim() } | Where-Object { $_ }) }
$chain = @(foreach ($name in $chain) {
    if ($name -ieq 'Gemini') { 'Gemini' }
    elseif ($name -ieq 'OpenAI') { 'OpenAI' }
    elseif ($name -cmatch '^[A-Za-z0-9-]{1,20}$') { $name }
    else { throw "Ten '$name' chi gom chu, so, gach ngang, toi da 20 ky tu. Tep cu chua bi thay doi." }
})
if (@($chain | Sort-Object -Unique).Count -ne $chain.Count -or ($chain -join ', ').Length -gt 100) {
    throw 'Chuoi AI co ten trung nhau hoac dai qua 100 ky tu. Tep cu chua bi thay doi.'
}
$endpoints = @()
if ($localConfig.ContainsKey('OpenAiCompatible') -and $localConfig['OpenAiCompatible'] -is [System.Collections.IDictionary] -and $localConfig['OpenAiCompatible'].ContainsKey('Endpoints')) {
    $endpoints = @(Get-ConfigList $localConfig['OpenAiCompatible']['Endpoints'])
}
$knownUrls = @{ Groq = 'https://api.groq.com/openai/v1'; Cerebras = 'https://api.cerebras.ai/v1'; OpenRouter = 'https://openrouter.ai/api/v1' }
$knownModels = @{ Groq = 'openai/gpt-oss-120b'; Cerebras = 'gpt-oss-120b' }
$chainEntries = @()
foreach ($name in $chain) {
    if ($name -eq $provider) { continue }
    if ($name -in @('Gemini', 'OpenAI')) {
        $chainEntries += @{ Name = $name; Key = (Read-Host "$name API key (Enter = giu nguyen key cua $name)" -AsSecureString) }
        continue
    }
    $endpoint = $endpoints | Where-Object { $_['Name'] -eq $name } | Select-Object -First 1
    $currentUrl = if ($endpoint -and $endpoint['BaseUrl']) { [string]$endpoint['BaseUrl'] } else { [string]$knownUrls[$name] }
    $currentEndpointModel = if ($endpoint -and $endpoint['Model']) { [string]$endpoint['Model'] } else { [string]$knownModels[$name] }
    $urlInput = Read-Host "Dia chi API $name [$currentUrl] (Enter = giu nguyen)"
    $endpointModelInput = Read-Host "Model $name [$currentEndpointModel] (Enter = giu nguyen)"
    $chainEntries += @{
        Name = $name
        Url = if ([string]::IsNullOrWhiteSpace($urlInput)) { $currentUrl } else { $urlInput.Trim() }
        Model = if ([string]::IsNullOrWhiteSpace($endpointModelInput)) { $currentEndpointModel } else { $endpointModelInput.Trim() }
        Key = (Read-Host "$name API key (Enter = giu nguyen key cua $name)" -AsSecureString)
    }
}

$temporaryPath = $null
$plainKey = $null
$plainPassword = $null
$plainConnection = $null
try {
    Ensure-ConfigSection $localConfig 'AI'
    $localConfig['AI']['Provider'] = $provider
    # Unwrap secrets only for this authorized local save; never pass them on a command line.
    if ($apiKeyInput.Length -gt 0) {
        $plainKey = Reveal-ForLocalSave $apiKeyInput
        if ([string]::IsNullOrWhiteSpace($plainKey)) { throw 'API key khong duoc chi gom khoang trang. Tep cu chua bi thay doi.' }
        Ensure-ConfigSection $localConfig $provider
        $localConfig[$provider]['ApiKey'] = $plainKey.Trim()
    }
    if ($demoPasswordInput.Length -gt 0) {
        $plainPassword = Reveal-ForLocalSave $demoPasswordInput
        if ($plainPassword.Length -lt 10 -or $plainPassword -cnotmatch '[A-Z]' -or $plainPassword -cnotmatch '[a-z]' -or $plainPassword -notmatch '[0-9]' -or $plainPassword -notmatch '[^a-zA-Z0-9]') {
            throw 'Mat khau mau can >=10 ky tu, chu hoa, chu thuong, so va ky tu dac biet. Tep cu chua bi thay doi.'
        }
        Ensure-ConfigSection $localConfig 'Seed'
        $localConfig['Seed']['Password'] = $plainPassword
    }
    if ($connectionInput.Length -gt 0) {
        $plainConnection = Reveal-ForLocalSave $connectionInput
        if ([string]::IsNullOrWhiteSpace($plainConnection)) { throw 'Connection string khong duoc chi gom khoang trang. Tep cu chua bi thay doi.' }
        Ensure-ConfigSection $localConfig 'ConnectionStrings'
        $localConfig['ConnectionStrings']['DefaultConnection'] = $plainConnection.Trim()
    }
    if (-not [string]::IsNullOrWhiteSpace($modelInput)) {
        Ensure-ConfigSection $localConfig $provider
        $localConfig[$provider]['Model'] = $modelInput.Trim()
    }
    $localConfig['AI']['Providers'] = @($chain)
    foreach ($entry in $chainEntries) {
        $name = $entry.Name
        if ($name -notin @('Gemini', 'OpenAI')) {
            if ($entry.Url -notmatch '^https://[^\s?#@]+$') { throw "Dia chi API cua $name phai la https://..., khong chua khoang trang, ? hoac #. Tep cu chua bi thay doi." }
            if ([string]::IsNullOrWhiteSpace($entry.Model)) { throw "Chua nhap model cho $name. Tep cu chua bi thay doi." }
            $endpoint = $endpoints | Where-Object { $_['Name'] -eq $name } | Select-Object -First 1
            if (-not $endpoint) { $endpoint = @{}; $endpoints += ,$endpoint }
            $endpoint['Name'] = $name
            $endpoint['BaseUrl'] = $entry.Url
            $endpoint['Model'] = $entry.Model
        }
        if ($entry.Key.Length -gt 0) {
            $plainChainKey = Reveal-ForLocalSave $entry.Key
            if ([string]::IsNullOrWhiteSpace($plainChainKey)) { throw "API key cua $name khong duoc chi gom khoang trang. Tep cu chua bi thay doi." }
            if ($name -in @('Gemini', 'OpenAI')) { Ensure-ConfigSection $localConfig $name; $localConfig[$name]['ApiKey'] = $plainChainKey.Trim() }
            else { $endpoint['ApiKey'] = $plainChainKey.Trim() }
            $plainChainKey = $null
        }
    }
    if ($endpoints.Count -gt 0) {
        Ensure-ConfigSection $localConfig 'OpenAiCompatible'
        $localConfig['OpenAiCompatible']['Endpoints'] = @($endpoints)
    }

    # Temporary credentials stay in the user profile outside the source tree.
    $temporaryDirectory = Split-Path -Parent $localPath
    if (-not (Test-Path -LiteralPath $temporaryDirectory)) { New-Item -ItemType Directory -Path $temporaryDirectory | Out-Null }
    $temporaryPath = Join-Path $temporaryDirectory ('.local-config-' + [Guid]::NewGuid().ToString('N') + '.json')
    $serializedConfig = $localConfig | ConvertTo-Json -Depth 100
    [IO.File]::WriteAllText($temporaryPath, $serializedConfig, (New-Object Text.UTF8Encoding($false)))
    # Preserve changes made by another setup window while these prompts were open.
    if ([IO.File]::Exists($localPath) -ne $localExisted) {
        throw 'User-secrets da thay doi trong khi nhap. Chua ghi de; hay chay lai.'
    }
    if ($localExisted) {
        $currentBytes = [IO.File]::ReadAllBytes($localPath)
        if ([Convert]::ToBase64String($currentBytes) -cne [Convert]::ToBase64String($originalBytes)) {
            throw 'User-secrets da thay doi trong khi nhap. Chua ghi de; hay chay lai.'
        }
        [IO.File]::Replace($temporaryPath, $localPath, [NullString]::Value)
    }
    else { [IO.File]::Move($temporaryPath, $localPath) }
    $temporaryPath = $null
    Write-Host 'Da luu cau hinh cuc bo. Chay .\Run.ps1 de khoi dong.'
    Write-Host 'Doi Seed:Password chi anh huong tai khoan mau chua ton tai; khong reset mat khau tai khoan cu.'
}
finally {
    if ($temporaryPath -and (Test-Path -LiteralPath $temporaryPath)) { Remove-Item -LiteralPath $temporaryPath -Force }
    $plainKey = $null; $plainPassword = $null; $plainConnection = $null; $plainChainKey = $null; $serializedConfig = $null; $localConfig = $null; $endpoints = $null
    $originalBytes = $null; $currentBytes = $null
    $apiKeyInput.Dispose(); $demoPasswordInput.Dispose(); $connectionInput.Dispose()
    foreach ($entry in $chainEntries) { $entry.Key.Dispose() }
}
