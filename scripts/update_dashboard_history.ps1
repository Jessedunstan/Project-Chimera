# UTF-8 with BOM
$filePath = "docs/dashboard/design_lab.html"
$content = [System.IO.File]::ReadAllText($filePath, [System.Text.Encoding]::UTF8)

# 1. Remove the multi-lab timeline section
$pattern = '(?s)\s*<!-- MULTI-LAB R&D PROGRESS TIMELINE & ACTIVITY FEED -->.*?</section>'
if ($content -match $pattern) {
    $content = $content -replace $pattern, ""
    Write-Host "Removed multi-lab timeline section successfully."
} else {
    Write-Host "Multi-lab timeline section pattern did not match or already removed."
}

[System.IO.File]::WriteAllText($filePath, $content, [System.Text.Encoding]::UTF8)
Write-Host "Saved updated design_lab.html"
