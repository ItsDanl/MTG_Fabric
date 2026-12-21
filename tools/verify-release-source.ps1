# Pin the GitHub Game release to the commit captured by local build/package.
function Read-PackageSourceCommit([string]$ReceiptPath) {
    $raw = [IO.File]::ReadAllText($ReceiptPath)
    if (!$raw.Length -or $raw.Length -gt 65536) { throw 'Invalid package receipt length.' }
    $quota = [Xml.XmlDictionaryReaderQuotas]::new()
    $quota.MaxDepth = 8
    $quota.MaxStringContentLength = 65536
    $reader = [Runtime.Serialization.Json.JsonReaderWriterFactory]::CreateJsonReader(
        [Text.UTF8Encoding]::new($false, $true).GetBytes($raw), $quota)
    try {
        $document = [Xml.XmlDocument]::new()
        $document.XmlResolver = $null
        $document.Load($reader)
    } finally { $reader.Dispose() }
    $root = $document.DocumentElement
    $pins = @($root.ChildNodes | Where-Object { $_.LocalName -ieq 'sourceCommit' })
    if ($root.GetAttribute('type') -cne 'object' -or $pins.Count -ne 1 -or
        $pins[0].LocalName -cne 'sourceCommit' -or $pins[0].GetAttribute('type') -cne 'string' -or
        $pins[0].InnerText -cnotmatch '\A[a-f0-9]{40}\z') {
        throw 'No unambiguous clean-build source commit in verified.json. Rebuild the package from a clean checkout.'
    }
    return $pins[0].InnerText
}

function Assert-GameSourceTag([string]$Repo, [string]$Tag, [string]$ExpectedCommit) {
    if ($Repo -cnotmatch '\A[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+\z' -or
        $Tag -cnotmatch '\Agame-\d{4}\.\d{2}\.\d{2}\.\d{6}\z' -or
        $ExpectedCommit -cnotmatch '\A[a-f0-9]{40}\z') { throw 'Invalid game source identity.' }
    $endpoint = "repos/$Repo/git/ref/tags/$Tag"
    $ref = "refs/tags/$Tag"
    $tagObject = $null
    $seen = @{}
    for ($n = 0; $n -lt 8; $n++) {
        $lines = @(& gh api --hostname github.com $endpoint 2>$null)
        if ($LASTEXITCODE -ne 0 -or !$lines.Count) { throw "Cannot verify remote source tag $Tag." }
        $body = $lines -join "`n"
        if ($body.Length -gt 65536) { throw "Invalid response for source tag $Tag." }
        $record = $body | ConvertFrom-Json
        if ($n -eq 0) {
            if ($record.ref -isnot [string] -or $record.ref -cne $ref) { throw "Unexpected remote source ref for $Tag." }
        } elseif ($record.sha -isnot [string] -or $record.sha -cne $tagObject) {
            throw "Unexpected annotated tag object for $Tag."
        }
        $object = $record.object
        $sha = $object.sha
        if ($sha -isnot [string] -or $sha -cnotmatch '\A[a-f0-9]{40}\z' -or $object.type -isnot [string]) {
            throw "Invalid remote source object for $Tag."
        }
        if ($object.type -ceq 'commit') {
            if ($sha -cne $ExpectedCommit) { throw "Remote source tag $Tag does not match the verified build commit." }
            return
        }
        if ($object.type -cne 'tag' -or $seen.ContainsKey($sha)) { throw "Unsupported or cyclic remote source tag $Tag." }
        $seen[$sha] = $true
        $tagObject = $sha
        $endpoint = "repos/$Repo/git/tags/$sha"
    }
    throw "Remote source tag $Tag did not resolve to a commit."
}
