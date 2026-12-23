param([string]$Root, [string]$Manifest)

$ErrorActionPreference = 'Stop'
$paths = Get-Content -LiteralPath $Manifest -Raw -Encoding UTF8 | ConvertFrom-Json
$comments = @(foreach ($path in $paths) {
    $tokens = $null
    $errors = $null
    [void][System.Management.Automation.Language.Parser]::ParseFile(
        (Join-Path $Root $path), [ref]$tokens, [ref]$errors)
    if ($errors) { throw "$path $($errors[0].Message)" }
    foreach ($token in $tokens) {
        if ($token.Kind -eq 'Comment') {
            ,@($path, $token.Extent.StartLineNumber, $token.Extent.StartColumnNumber, $token.Text)
        }
    }
})
ConvertTo-Json -InputObject $comments -Compress
