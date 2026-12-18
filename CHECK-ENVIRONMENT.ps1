Write-Host '--- .NET ---'; dotnet --version
Write-Host '--- Node ---'; node --version
Write-Host '--- npm ---'; npm --version
Write-Host '--- Tesseract ---'; if (Get-Command tesseract -ErrorAction SilentlyContinue) { tesseract --list-langs } else { Write-Warning 'Tesseract सापडला नाही' }
Write-Host '--- PDF converter ---'; if (Get-Command pdftoppm -ErrorAction SilentlyContinue) { pdftoppm -h 2>&1 | Select-Object -First 2 } else { Write-Warning 'pdftoppm सापडला नाही' }
