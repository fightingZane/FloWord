#Requires -Version 7.2
# 定位微软签名的 WebView2 固定版和 VS x64 CRT。只在全新目录构建，不启动应用或安装系统组件。
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string]$WebView2Cab,
    [string]$VcRedist,
    [string]$NuGetSource,
    [string]$OutputDir = 'release'
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$cab = Get-Item -LiteralPath $WebView2Cab
if ($cab.Name -notmatch '^Microsoft\.WebView2\.FixedVersionRuntime\.(\d+\.\d+\.\d+\.\d+)\.x64\.cab$') {
    throw '请选择微软提供的 x64 WebView2 Fixed Version CAB 文件'
}
$webVersion = $Matches[1]
function Assert-MicrosoftFile([string]$File) {
    $signature = Get-AuthenticodeSignature -LiteralPath $File
    if ($signature.Status -ne 'Valid' -or $signature.SignerCertificate.Subject -notmatch '(^|, )O=Microsoft Corporation(,|$)') {
        throw "无法验证微软签名 $File"
    }
}
Assert-MicrosoftFile $cab.FullName
if (!$VcRedist) {
    $vswhere = Join-Path (Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio') 'Installer\vswhere.exe'
    if (!(Test-Path -LiteralPath $vswhere)) { throw '请用 -VcRedist 指定 VS 的 x64 Microsoft.VC*.CRT 目录' }
    $vs = & $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Redist.14.Latest -property installationPath
    if (!$vs) { $vs = & $vswhere -latest -products '*' -property installationPath }
    if ($vs) {
        $VcRedist = Get-ChildItem -Directory -Path (Join-Path $vs 'VC\Redist\MSVC\*\x64\Microsoft.VC*.CRT') |
            Sort-Object { [Version]$_.Parent.Parent.Name } -Descending | Select-Object -First 1 -ExpandProperty FullName
    }
}
if (!$VcRedist -or !(Test-Path -LiteralPath (Join-Path $VcRedist 'msvcp140.dll'))) {
    throw '缺少 x64 VC++ 运行库，请用 -VcRedist 指定 Microsoft.VC*.CRT 目录'
}
$crt = (Resolve-Path -LiteralPath $VcRedist).Path
if ((Split-Path -Leaf (Split-Path -Parent $crt)) -ne 'x64') { throw '仅支持 x64 运行库' }
$destination = [IO.Path]::GetFullPath($OutputDir)
$token = [Guid]::NewGuid().ToString('N').Substring(0, 8)
$stage = Join-Path $repo "test-results\native\standalone-$token"
$app = Join-Path $stage 'app'
New-Item -ItemType Directory -Path $stage | Out-Null

function Invoke-BuildStep([string]$Tool, [string[]]$Parameters) {
    & $Tool @Parameters
    if ($LASTEXITCODE) { throw "$Tool 执行失败，退出码 $LASTEXITCODE" }
}
Push-Location $repo
try {
    Write-Host "构建目录 $stage"
    Invoke-BuildStep 'node' @('scripts/prepare-ocr-assets.mjs')
    Invoke-BuildStep 'node' @('scripts/prepare-dictionary.mjs')
    Invoke-BuildStep 'node' @('scripts/standalone-web.mjs', $stage)
    Invoke-BuildStep 'node' @('windows/content/build.mjs', "$stage\content")
    $parameters = @('publish', 'windows/FlowWord/FlowWord.csproj', '-c', 'Release', '-r', 'win-x64',
        '-p:Platform=x64', '--self-contained', 'true', '-p:WindowsAppSDKSelfContained=true',
        "-p:FloWordWebRoot=$stage\web", "-p:FloWordContentRoot=$stage\content",
        '--artifacts-path', "$stage\sdk", '--disable-build-servers', '-p:UseSharedCompilation=false', '-o', $app)
    if ($NuGetSource) { $parameters += @('--source', $NuGetSource, '-p:NuGetAudit=false') }
    Invoke-BuildStep 'dotnet' $parameters
    $ext = Join-Path $stage 'extensions\chrome-mv3'
    Invoke-BuildStep 'node' @('windows/content/bundle-extension.mjs', $app, $ext)
    foreach ($file in Get-ChildItem -LiteralPath $crt -File -Filter '*.dll') {
        Assert-MicrosoftFile $file.FullName
        Copy-Item -LiteralPath $file.FullName -Destination $app
    }
    $unpacked = Join-Path $stage 'fixed'
    New-Item -ItemType Directory -Path $unpacked | Out-Null
    & "$env:SystemRoot\System32\expand.exe" $cab.FullName '-F:*' $unpacked *> "$stage\expand.log"
    if ($LASTEXITCODE) { throw "WebView2 解包失败，见 $stage\expand.log" }
    $engine = @(Get-ChildItem -LiteralPath $unpacked -Recurse -File -Filter 'msedgewebview2.exe')
    if ($engine.Count -ne 1 -or $engine[0].VersionInfo.ProductVersion -ne $webVersion) { throw 'WebView2 版本不匹配' }
    Assert-MicrosoftFile $engine[0].FullName
    Copy-Item -LiteralPath $engine[0].DirectoryName -Destination (Join-Path $app 'WebView2Fixed') -Recurse
    foreach ($relative in @('FlowWord.exe','FlowWord.dll','coreclr.dll','hostfxr.dll','hostpolicy.dll','System.Private.CoreLib.dll',
        'Microsoft.UI.Xaml.dll','Microsoft.WindowsAppRuntime.dll','Microsoft.WindowsAppRuntime.pri','msvcp140.dll','vcruntime140_1.dll',
        'WebView2Loader.dll','WebView2Fixed\msedgewebview2.exe','WebView2Fixed\msedge.dll','web\index.html','web\native\content.js',
        'web\dictionary\LICENSE.txt','web\ocr\ASSETS.json','runtimes\win-x64\whisper.dll','extension-index.json','extension\popup.html')) {
        if (!(Test-Path -LiteralPath (Join-Path $app $relative) -PathType Leaf)) { throw "缺少运行文件 $relative" }
    }
    $runtime = (Get-Content -Raw -LiteralPath "$app\FlowWord.runtimeconfig.json" | ConvertFrom-Json).runtimeOptions
    if (!$runtime.includedFrameworks -or $runtime.framework -or $runtime.frameworks) { throw '仍然依赖系统 .NET 运行时' }
    Copy-Item -LiteralPath 'windows/STANDALONE.md' -Destination "$app\使用说明.txt"
    Copy-Item -LiteralPath 'LICENSE' -Destination "$app\LICENSE-FloWord.txt"
    Invoke-BuildStep 'node' @('scripts/package-native.mjs', '--source', $app, '--manifest-only')
    $stream = [IO.File]::OpenRead("$app\FlowWord.dll")
    try {
        $pe = [System.Reflection.PortableExecutable.PEReader]::new($stream)
        $md = [System.Reflection.Metadata.PEReaderExtensions]::GetMetadataReader($pe)
        $build = $md.GetGuid($md.GetModuleDefinition().Mvid).ToString('N').Substring(0, 8)
    } finally { if ($pe) { $pe.Dispose() }; $stream.Dispose() }
    New-Item -ItemType Directory -Path $destination -Force | Out-Null
    $zip = Join-Path $destination "FloWord-$build-win-x64-standalone.zip"
    if (Test-Path -LiteralPath $zip) { throw "已存在同名包，请换一个 -OutputDir。已保留 $zip" }
    [IO.Compression.ZipFile]::CreateFromDirectory($app, $zip, [IO.Compression.CompressionLevel]::Optimal, $false)
    $info = [ordered]@{
        package = (Split-Path -Leaf $zip); build = $build; sha256 = (Get-FileHash -LiteralPath $zip).Hash
        version = (Get-Item -LiteralPath "$app\FlowWord.dll").VersionInfo.ProductVersion
        webview2 = $webVersion; dotnet = $runtime.includedFrameworks[0].version
        extension = (Get-Content -Raw -LiteralPath "$ext\manifest.json" | ConvertFrom-Json).version
    }
    $info | ConvertTo-Json | Set-Content -LiteralPath "$stage\build.json" -Encoding utf8
    $info | ConvertTo-Json
} finally { Pop-Location }
