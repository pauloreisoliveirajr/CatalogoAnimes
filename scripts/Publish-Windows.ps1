[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [ValidatePattern('^\d+\.\d+\.\d+(-[a-zA-Z0-9]+(\.[a-zA-Z0-9]+)*)?$')]
    [string] $Version
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$artifacts = Join-Path $root 'artifacts'
$staging = Join-Path $artifacts ('.staging-' + [Guid]::NewGuid().ToString('N'))
$app = Join-Path $staging 'app'
$launcher = Join-Path $staging 'launcher'

function Add-Notices($ProjectDirectory, $Destination) {
    Copy-Item -LiteralPath (Join-Path $root 'LICENSE') -Destination $Destination
    $assetsPath = Join-Path $root "$ProjectDirectory/obj/project.assets.json"
    $assets = Get-Content -LiteralPath $assetsPath -Raw | ConvertFrom-Json -AsHashtable
    $packagePaths = @($assets.libraries.Values | Where-Object type -eq 'package' | ForEach-Object path)
    $packagePaths += @($assets.project.frameworks.Values.downloadDependencies | ForEach-Object {
        $version = $_.version.Trim('[', ']').Split(',')[0].Trim()
        "$($_.name.ToLowerInvariant())/$version"
    })
    foreach ($packagePath in $packagePaths | Sort-Object -Unique) {
        $package = $assets.packageFolders.Keys | ForEach-Object { Join-Path $_ $packagePath } |
            Where-Object { Test-Path -LiteralPath $_ -PathType Container } | Select-Object -First 1
        if (!$package) { continue }
        $files = @(Get-ChildItem -LiteralPath $package -File | Where-Object {
            $_.Name -match '^(license|copying|notice|third-party-notices)(\.(txt|md))?$'
        })
        if (!$files.Count) { continue }
        $noticesFolder = Join-Path $Destination ('licencas/' + $packagePath)
        New-Item -ItemType Directory -Path $noticesFolder -Force | Out-Null
        Copy-Item -LiteralPath $files.FullName -Destination $noticesFolder
    }
}

New-Item -ItemType Directory -Path $staging | Out-Null
try {
    dotnet publish (Join-Path $root 'CatalogoAnimes.Web/CatalogoAnimes.Web.csproj') `
        -c Release -r win-x64 --self-contained true "-p:Version=$Version" -o $app
    if ($LASTEXITCODE -ne 0) { throw 'Falha ao publicar o catálogo.' }

    dotnet publish (Join-Path $root 'CatalogoAnimes.FolderLauncher/CatalogoAnimes.FolderLauncher.csproj') `
        -c Release -r win-x64 --self-contained true "-p:Version=$Version" `
        -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o $launcher
    if ($LASTEXITCODE -ne 0) { throw 'Falha ao publicar o iniciador.' }

    Add-Notices 'CatalogoAnimes.Web' $app
    Add-Notices 'CatalogoAnimes.FolderLauncher' $launcher

    $files = Get-ChildItem -LiteralPath $app | Where-Object {
        $_.Name -ne 'App_Data' -and $_.Extension -notin '.pdb', '.db', '.cer', '.pfx', '.p12', '.pem', '.key' -and
        $_.Name -notlike 'appsettings.*.json'
    }
    $zip = Join-Path $artifacts "AcervoAnime-$Version-win-x64.zip"
    Compress-Archive -LiteralPath $files.FullName -DestinationPath $zip -CompressionLevel Fastest -Force
    $launcherZip = Join-Path $artifacts "AcervoAnime-Iniciador-$Version-win-x64.zip"
    $launcherFiles = Get-ChildItem -LiteralPath $launcher | Where-Object Extension -ne '.pdb'
    Compress-Archive -LiteralPath $launcherFiles.FullName -DestinationPath $launcherZip -CompressionLevel Fastest -Force
    Get-Item -LiteralPath $zip, $launcherZip
}
finally {
    $resolvedArtifacts = (Resolve-Path -LiteralPath $artifacts).Path
    $resolvedStaging = (Resolve-Path -LiteralPath $staging).Path
    if ((Split-Path $resolvedStaging -Parent) -eq $resolvedArtifacts -and
        (Split-Path $resolvedStaging -Leaf) -match '^\.staging-[0-9a-f]{32}$') {
        Remove-Item -LiteralPath $resolvedStaging -Recurse -Force
    }
}
