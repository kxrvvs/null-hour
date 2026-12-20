function Get-NullHourVersion {
    param([Parameter(Mandatory = $true)][string]$RepositoryRoot)

    $version = (Get-Content -LiteralPath (Join-Path $RepositoryRoot 'VERSION') -Raw).Trim()
    if ($version -notmatch '^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)$') {
        throw 'VERSION must contain a numeric major.minor.patch version, such as 1.0.0.'
    }
    foreach ($part in $version.Split('.')) {
        $number = 0
        if (![int]::TryParse($part, [ref]$number) -or $number -gt 65534) {
            throw 'Each VERSION component must be between 0 and 65534.'
        }
    }
    return $version
}
