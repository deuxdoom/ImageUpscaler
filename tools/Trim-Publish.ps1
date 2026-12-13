param([Parameter(Mandatory=$true)][string]$Publish)
. "$PSScriptRoot\Environment.ps1"
# Removes runtime-pack files this WinForms app never loads, then proves every assembly the app
# references is still present. Type-forwarding facades and name-loaded helpers are kept on purpose.
$Publish = Assert-WorkspacePath $Publish $TaskTemp
if (-not (Test-Path -LiteralPath $Publish -PathType Container)) { throw 'Publish folder does not exist' }
if (Get-ChildItem -LiteralPath $Publish -Recurse -Force | Where-Object { $_.Attributes -band [IO.FileAttributes]::ReparsePoint } | Select-Object -First 1) { throw 'Publish contains linked content' }
$Groups = [ordered]@{
    # WPF ships in the desktop runtime pack; this app only uses Windows Forms.
    'WPF' = @('PresentationCore.dll','PresentationFramework.dll','PresentationFramework.Aero.dll','PresentationFramework.Aero2.dll','PresentationFramework.AeroLite.dll','PresentationFramework.Classic.dll','PresentationFramework.Luna.dll','PresentationFramework.Royale.dll','PresentationFramework-SystemCore.dll','PresentationFramework-SystemData.dll','PresentationFramework-SystemDrawing.dll','PresentationFramework-SystemXml.dll','PresentationFramework-SystemXmlLinq.dll','PresentationUI.dll','ReachFramework.dll','System.Xaml.dll','WindowsBase.dll','System.Windows.Controls.Ribbon.dll','System.Windows.Input.Manipulations.dll','System.Windows.Presentation.dll','System.Printing.dll','System.IO.Packaging.dll','UIAutomationClient.dll','UIAutomationClientSideProviders.dll','UIAutomationProvider.dll','UIAutomationTypes.dll','WindowsFormsIntegration.dll','DirectWriteForwarder.dll','wpfgfx_cor3.dll','PenImc_cor3.dll','D3DCompiler_47_cor3.dll','PresentationNative_cor3.dll','vcruntime140_cor3.dll')
    # Visual Studio designer support.
    'Designer' = @('System.Windows.Forms.Design.dll','System.Windows.Forms.Design.Editors.dll')
    # Debugger, dump and symbol readers; unused when the app runs normally.
    'Debugging' = @('Microsoft.DiaSymReader.Native.amd64.dll','mscordaccore.dll','mscordaccore_amd64_amd64_*.dll','mscordbi.dll','createdump.exe')
    # Optional runtime parts: standalone GC (only with DOTNET_GCName) and HTTP/3 (HttpClient here uses HTTP/1.1-2).
    'Optional runtime' = @('clrgc.dll','msquic.dll')
    # Libraries for features the app does not use; none is referenced by the app or its dependencies.
    'Unused libraries' = @('System.Data.Common.dll','System.Private.DataContractSerialization.dll','Microsoft.VisualBasic.Core.dll','Microsoft.VisualBasic.Forms.dll','System.DirectoryServices.dll','Microsoft.CSharp.dll','System.Linq.Parallel.dll','System.Linq.Queryable.dll','System.Diagnostics.EventLog.Messages.dll','System.Diagnostics.PerformanceCounter.dll','System.Security.Cryptography.Pkcs.dll','System.Security.Cryptography.Xml.dll','System.Transactions.Local.dll','System.Net.HttpListener.dll','System.Net.Mail.dll','System.Net.WebSockets.dll','System.Net.WebSockets.Client.dll','System.Net.Http.Json.dll','System.Net.Ping.dll','System.CodeDom.dll','System.Threading.Tasks.Dataflow.dll','System.Threading.Tasks.Parallel.dll','System.Formats.Tar.dll','System.ComponentModel.Annotations.dll','System.IO.Pipes.dll','System.IO.IsolatedStorage.dll','System.Runtime.InteropServices.JavaScript.dll')
}
$Removed = 0L
foreach ($Group in $Groups.GetEnumerator()) {
    foreach ($Pattern in $Group.Value) {
        Get-ChildItem -LiteralPath $Publish -File -Filter $Pattern | ForEach-Object {
            if (-not $_.FullName.StartsWith($Publish + '\',[StringComparison]::OrdinalIgnoreCase)) { throw 'Unsafe trim path' }
            $script:Removed += $_.Length; Remove-Item -LiteralPath $_.FullName
        }
    }
}
Get-ChildItem -LiteralPath $Publish -Recurse -File -Filter '*.pdb' | ForEach-Object {
    if (-not $_.FullName.StartsWith($Publish + '\',[StringComparison]::OrdinalIgnoreCase)) { throw 'Unsafe debug file path' }
    $script:Removed += $_.Length; Remove-Item -LiteralPath $_.FullName
}
# Korean resources stay for the Korean UI; other runtime translations are unused.
foreach ($Culture in @('cs','de','es','fr','it','ja','pl','pt-BR','ru','tr','zh-Hans','zh-Hant')) {
    $Target = [IO.Path]::GetFullPath((Join-Path $Publish $Culture))
    if (-not $Target.StartsWith($Publish + '\',[StringComparison]::OrdinalIgnoreCase)) { throw 'Unsafe culture path' }
    if (Test-Path -LiteralPath $Target) { $script:Removed += (Get-ChildItem -LiteralPath $Target -Recurse -File | Measure-Object Length -Sum).Sum; Remove-Item -LiteralPath $Target -Recurse }
}

# Reference guard: walk assembly references from the app and fail if any referenced file was trimmed.
Add-Type -AssemblyName System.Reflection.Metadata
function Get-AssemblyReferences([string]$Path) {
    $Stream = [IO.File]::OpenRead($Path)
    $Reader = $null
    try {
        $Reader = [System.Reflection.PortableExecutable.PEReader]::new($Stream)
        if (-not $Reader.HasMetadata) { return @() }
        $Metadata = [System.Reflection.Metadata.PEReaderExtensions]::GetMetadataReader($Reader)
        return @($Metadata.AssemblyReferences | ForEach-Object { $Metadata.GetString($Metadata.GetAssemblyReference($_).Name) })
    } finally { if ($Reader) { $Reader.Dispose() }; $Stream.Dispose() }
}
$Seen = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
$Queue = [Collections.Generic.Queue[string]]::new()
# StackTrace and Resources.Extensions are loaded by name, not by reference.
foreach ($Root in @('ImageUpscaler.App','System.Diagnostics.StackTrace','System.Resources.Extensions')) { [void]$Seen.Add($Root); $Queue.Enqueue($Root) }
$Missing = [Collections.Generic.List[string]]::new()
while ($Queue.Count) {
    $Name = $Queue.Dequeue()
    $File = Join-Path $Publish "$Name.dll"
    if (-not (Test-Path -LiteralPath $File)) { $Missing.Add($Name); continue }
    if ($Name -eq 'System.Private.CoreLib') { continue }
    foreach ($Reference in Get-AssemblyReferences $File) { if ($Seen.Add($Reference)) { $Queue.Enqueue($Reference) } }
}
if ($Missing.Count) { throw "Trimmed or missing assemblies are still referenced: $($Missing -join ', ')" }
Write-Output ("Trimmed {0:N1} MiB of unused runtime files; {1} referenced assemblies verified" -f ($Removed/1MB), $Seen.Count)
