$f = 'src\ITStockM.WebApi\Components\Pages\auth\Login.razor.cs'
$content = Get-Content $f -Raw

# Remettre le using manquant
$content = $content -replace "using Microsoft.AspNetCore.Components;`r`n", "using Microsoft.AspNetCore.Components;`r`nusing Microsoft.AspNetCore.Components.Forms;`r`n"

# Rajouter la méthode manquante juste avant la fermeture de la classe
$oldEnding = "        }`r`n    }`r`n}"
$newEnding = @"
        }

        private Task HandleInvalidLoginSubmit(EditContext _)
        {
            isSubmitting = false;
            errorMessage = string.Empty;
            return Task.CompletedTask;
        }
    }
}
"@
$content = $content -replace [regex]::Escape($oldEnding) + "$", $newEnding

Set-Content -Path $f -Value $content
Write-Host "Done"