$f = 'src\ITStockM.WebApi\Components\Pages\auth\Login.razor.cs'
$lines = Get-Content $f

# Ajouter le using manquant après la ligne "using Microsoft.AspNetCore.Components;"
$newLines = @()
foreach ($line in $lines) {
    $newLines += $line
    if ($line.Trim() -eq 'using Microsoft.AspNetCore.Components;') {
        $newLines += 'using Microsoft.AspNetCore.Components.Forms;'
    }
}

# Trouver l'index de la derniere ligne "        }" avant les 2 dernieres accolades
# On insere la nouvelle methode juste avant l'avant-derniere ligne "    }"
$lastIndex = $newLines.Count - 1
# newLines[lastIndex] devrait etre "}"
# newLines[lastIndex-1] devrait etre "    }"
$insertPos = $lastIndex - 1

$methodLines = @(
    ""
    "        private Task HandleInvalidLoginSubmit(EditContext _)"
    "        {"
    "            isSubmitting = false;"
    "            errorMessage = string.Empty;"
    "            return Task.CompletedTask;"
    "        }"
)

$result = $newLines[0..($insertPos-1)] + $methodLines + $newLines[$insertPos..$lastIndex]
Set-Content -Path $f -Value $result
Write-Host "Done"