# The XML converter is prebuilt in a sibling project. Only touch the two staged
# managed libraries, leaving the fingerprinted apphost and vendor dependencies intact.
param([Parameter(Mandatory)][string]$Stage)
$ErrorActionPreference='Stop'
foreach($name in 'xml-convert','EgoEngineLibrary') {
    $file=Join-Path $Stage "GRID2VR/payload/xml-convert/$name.dll"
    $bytes=[IO.File]::ReadAllBytes($file)
    $reader=[Reflection.PortableExecutable.PEReader]::new([IO.MemoryStream]::new($bytes,$false))
    try {
        foreach($entry in $reader.ReadDebugDirectory()) {
            if($entry.Type -ne 'CodeView') { continue }
            $path=$reader.ReadCodeViewDebugDirectoryData($entry).Path
            $leaf=[IO.Path]::GetFileName($path)
            if($path -eq $leaf) { continue }
            $headers=$reader.PEHeaders
            if($headers.PEHeader.CertificateTableDirectory.Size -or $headers.CorHeader.StrongNameSignatureDirectory.Size) {
                throw "Cannot change signed $name.dll. Supply a build with portable symbol paths."
            }
            # RSDS signature, GUID and age occupy 24 bytes. Preserve all three
            # and the record size. Only the NUL-terminated UTF-8 path changes.
            if($leaf -ne "$name.pdb" -or $entry.DataSize -ne 25+[Text.Encoding]::UTF8.GetByteCount($path)) {
                throw "Unexpected CodeView record in $name.dll."
            }
            $offset=$entry.DataPointer+24
            [Array]::Clear($bytes,$offset,$entry.DataSize-24)
            [Text.Encoding]::UTF8.GetBytes($leaf).CopyTo($bytes,$offset)
        }
    } finally { $reader.Dispose() }
    [IO.File]::WriteAllBytes($file,$bytes)
}
