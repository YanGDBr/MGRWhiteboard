#requires -Version 7.2
# Gera as duas edições a partir do mesmo executável. Não publica nem altera o repositório.
[CmdletBinding()]
param(
    [string]$Compiler = $env:ISCC_PATH,
    [switch]$NoRestore
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
Set-Location -LiteralPath $root
$version = ([xml](Get-Content Directory.Build.props -Raw)).Project.PropertyGroup.Version
if (-not $Compiler) {
    $Compiler = @(
        "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe"
        (Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Inno Setup 6\ISCC.exe')
        (Get-Command ISCC.exe -ErrorAction SilentlyContinue).Source
    ) | Where-Object { $_ -and (Test-Path -LiteralPath $_) } | Select-Object -First 1
}
if (-not $Compiler) { throw 'Informe o caminho do ISCC.exe com -Compiler.' }
$stage = (New-Item -ItemType Directory -Path "artifacts/work/$([Guid]::NewGuid().ToString('N'))" -Force).FullName
$out = (New-Item -ItemType Directory -Path "artifacts/releases/v$version" -Force).FullName
$full = Join-Path $stage 'Full'
$lite = Join-Path $stage 'Lite'
$publish = @('publish','src/MGR.App/MGR.App.csproj','-c','Release','-r','win-x64','--self-contained','true',
    '-p:PublishReadyToRun=true','-p:PublishTrimmed=false','-p:PublishSingleFile=false','-p:DebugType=None',
    '-p:DebugSymbols=false','-m:1','-o',$full)
if ($NoRestore) { $publish += '--no-restore' }
& dotnet @publish
if ($LASTEXITCODE -ne 0) { throw 'Falha ao gerar o aplicativo.' }

$notices = (New-Item -ItemType Directory -Path "$full/licenses" -Force).FullName
Copy-Item -LiteralPath LICENSE,THIRD-PARTY-NOTICES.md -Destination $notices
$source = "https://github.com/YanGDBr/MGRWhiteboard/tree/v$version"
@"
MGRWhiteboard $version · Copyright © 2026 YanGDBr
SPDX-License-Identifier: GPL-3.0-only

You may redistribute and modify this program under the GNU General Public
License version 3 only. It comes without warranty. See LICENSE for details.
Third-party components and optional models retain their own terms.

Você pode redistribuir e modificar este programa conforme a Licença Pública
Geral GNU, somente versão 3. Ele é fornecido sem garantia. Consulte LICENSE.
Componentes de terceiros e modelos opcionais mantêm suas próprias licenças.

Corresponding source code / Código-fonte correspondente
$source
"@ | Set-Content -LiteralPath "$notices/MGRWhiteboard.txt" -Encoding utf8
Copy-Item -Path "$PSScriptRoot/licenses/*.txt" -Destination $notices
Copy-Item -Path 'assets/fonts/*.txt','assets/fonts/handwriting/*.txt' -Destination $notices
Copy-Item -LiteralPath 'assets/app-icon/board.ico',"$PSScriptRoot/README.txt","$PSScriptRoot/Full.txt" -Destination $full
# Inclui as licenças e avisos fornecidos com os pacotes efetivamente restaurados.
$manifest = Get-Content 'src/MGR.App/obj/project.assets.json' -Raw | ConvertFrom-Json -AsHashtable
$packages = @($manifest.libraries.Values | Where-Object { $_.type -eq 'package' } | ForEach-Object { $_.path })
$runtime = (Get-Content "$full/MGRWhiteboard.runtimeconfig.json" -Raw | ConvertFrom-Json).runtimeOptions.includedFrameworks |
    Where-Object name -eq 'Microsoft.NETCore.App' | Select-Object -ExpandProperty version -First 1
$packages += "microsoft.netcore.app.runtime.win-x64/$runtime"
foreach ($id in $packages) {
    if ($id -match 'android|osx|macos|linux|wasm|ios|tvos') { continue }
    foreach ($folder in $manifest.packageFolders.Keys) {
        $pkg = Join-Path $folder $id
        if (-not (Test-Path -LiteralPath $pkg)) { continue }
        Get-ChildItem -LiteralPath $pkg -File | Where-Object Name -Match '^(LICENSE|Third-?Party-?Notices|NOTICE|COPYING)(\..*)?$' |
            ForEach-Object { Copy-Item -LiteralPath $_.FullName -Destination (Join-Path $notices (($id -replace '/','-')+'-'+$_.Name)) }
        break
    }
}

# A Lite nunca recebe os pesos externos nem o aviso exclusivo do pacote completo.
Get-ChildItem -LiteralPath $full -Recurse -File | ForEach-Object {
    $relative = [IO.Path]::GetRelativePath($full, $_.FullName)
    if ($relative -notlike 'assets\models\second-opinion\*' -and $relative -notin @('Full.txt','licenses\CC-BY-NC-SA-4.0.txt')) {
        $target = Join-Path $lite $relative
        [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($target))
        Copy-Item -LiteralPath $_.FullName -Destination $target
    }
}

$checksums = foreach ($isFull in @($true,$false)) {
    $suffix = if ($isFull) { '' } else { '-Lite' }
    $payload = if ($isFull) { $full } else { $lite }
    $base = "MGRWhiteboard-$version$suffix"
    $zip = Join-Path $stage "$base-Portable.zip"
    [IO.Compression.ZipFile]::CreateFromDirectory($payload, $zip, [IO.Compression.CompressionLevel]::Optimal, $false)
    $options = @('/Q',"/DAppVersion=$version","/DBaseName=$base","/DPayload=$payload","/DDestination=$stage")
    if ($isFull) { $options += '/DFull=1' }
    & $Compiler @options "$PSScriptRoot/MGRWhiteboard.iss" | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "Falha ao compilar $base." }
    foreach ($asset in @($zip, "$stage/$base-Setup.exe")) {
        $hash = (Get-FileHash -LiteralPath $asset -Algorithm SHA256).Hash.ToLowerInvariant()
        "$hash  $([IO.Path]::GetFileName($asset))"
    }
}
foreach ($line in $checksums) {
    $file = $line.Substring(66)
    Copy-Item -LiteralPath "$stage/$file" -Destination $out -Force
}
$checksums | Set-Content -LiteralPath "$out/SHA256SUMS.txt" -Encoding ascii
Write-Host "Pacotes gerados em $out"
