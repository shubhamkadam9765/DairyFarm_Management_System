# दुग्ध व्यवसाय व्यवस्थापन प्रणाली

ही Windows 10 आणि Windows 11 साठी तयार केलेली ASP.NET Core 8 + Angular 18 + SQL Server प्रणाली आहे. अॅपमधील मेनू व मुख्य फॉर्म मराठीत आहेत.

## महत्त्वाच्या सुविधा
- जनावरांची नोंद, खरेदी/विक्री/मृत्यू स्थिती
- अध्यक्षांच्या कागदावरील **१० दिवसांचे दूध विवरणपत्र** अपलोड, नोंदींची तपासणी, बेरीज व पडताळणी
- दूध नोंद ही सभासद/फार्मच्या १० दिवसांच्या विवरणपत्रावर आधारित आहे. **प्रत्येक जनावराचे रोजचे दूध नोंदवले जात नाही.**
- चारा खर्च, पशुवैद्यकीय खर्च, प्रजनन/गर्भधारणा आणि मासिक उत्पन्न-खर्च
- वापरकर्तानाव/पासवर्ड लॉगिन (PBKDF2 पासवर्ड हॅश + JWT; लॉगिननंतर API सुरक्षित)
- Tesseract OCR द्वारे फोटो/स्कॅन केलेल्या PDF मधील मजकूर वाचणे. OCR मजकूर फक्त संदर्भासाठी; मानवी तपासणी आवश्यक.

## सुरुवातीचे लॉगिन
- वापरकर्तानाव: `admin`
- तात्पुरता पासवर्ड: `Dairy@2026!`

**पहिल्यांदा वापरण्यापूर्वी पासवर्ड बदला.** `src/DairyFarm.Api/appsettings.json` मधील `Admin:PasswordSalt` आणि `Admin:PasswordHash` हे PBKDF2 values आहेत. पासवर्ड बदलण्यासाठी PowerShell मधून खालील कमांड चालवा; नवे values `appsettings.json` मध्ये बदला:

```powershell
$salt = New-Object byte[] 16; [Security.Cryptography.RandomNumberGenerator]::Fill($salt)
$pbkdf = [Security.Cryptography.Rfc2898DeriveBytes]::new('तुमचा-नवा-मजबूत-पासवर्ड', $salt, 210000, [Security.Cryptography.HashAlgorithmName]::SHA256)
[Convert]::ToBase64String($salt)
[Convert]::ToBase64String($pbkdf.GetBytes(32))
```
`Admin:PasswordSalt` मध्ये पहिला output आणि `Admin:PasswordHash` मध्ये दुसरा output ठेवा. `Jwt:SigningKey` सुद्धा किमान ३२ random bytes च्या वेगळ्या गुप्त key ने बदला. `appsettings.json` सार्वजनिक ठिकाणी शेअर करू नका.

## Windows 10/11 वर चालवण्याची पद्धत

### १. आवश्यक सॉफ्टवेअर
1. .NET 8 SDK स्थापित करा.
2. Node.js 20 LTS किंवा त्यानंतरची सुसंगत आवृत्ती स्थापित करा.
3. SQL Server Express किंवा SQL Server Developer आणि SSMS स्थापित करा.
4. OCR साठी Tesseract OCR स्थापित करा आणि `eng.traineddata` व `mar.traineddata` language files उपलब्ध ठेवा. Tesseract चा executable PATH मध्ये असावा.
5. PDF साठी Poppler for Windows स्थापित करा; `pdftoppm.exe` PATH मध्ये असावा. फोटोसाठी Poppler लागत नाही.

### २. डेटाबेस तयार करा
SSMS उघडा, `(localdb)\MSSQLLocalDB` ला जोडून `database/01_CreateSchema.sql` ही फाईल पूर्ण execute करा. SQL Server वेगळा वापरत असल्यास `src/DairyFarm.Api/appsettings.json` मधील `ConnectionStrings:DairyDb` बदला.

### ३. OCR executable तपासा
PowerShell मध्ये:
```powershell
tesseract --version
tesseract --list-langs
pdftoppm -h
```
`eng` आणि `mar` दिसले पाहिजेत. PATH मध्ये नसल्यास `appsettings.json` मधील `Ocr:TesseractPath` व `Ocr:PdfToPpmPath` मध्ये पूर्ण path द्या.

### ४. API सुरू करा
PowerShell विंडो १:
```powershell
cd DairyFarmManagementStarter\src\DairyFarm.Api
dotnet restore
dotnet run
```

### ५. Angular अॅप सुरू करा
PowerShell विंडो २:
```powershell
cd DairyFarmManagementStarterrontend
npm install
npm start
```
ब्राउझरमध्ये `http://localhost:4200` उघडा आणि लॉगिन करा.

## OCR कसे काम करते
- JPG/PNG फोटो किंवा PDF अपलोड करा.
- “OCR” प्रक्रिया कागदावरील मजकूर वाचते आणि कच्चा मजकूर जतन करते.
- हस्ताक्षर, कमी दर्जाचा फोटो, तिरपा कागद किंवा अस्पष्ट अंक चुकीने वाचले जाऊ शकतात. OCR सध्या मजकूर काढते; आकडे आपोआप दूध नोंदींमध्ये भरत नाही. त्यामुळे स्क्रीनवरील दूध/दर/रक्कम मूळ अध्यक्षांच्या कागदाशी जुळवूनच हाताने भरा आणि जतन करा.

## सुरक्षा आणि वापर
- हा स्थानिक विकासासाठीचा प्रारंभिक प्रकल्प आहे. इंटरनेटवर सार्वजनिकपणे deploy करण्यापूर्वी HTTPS, secret management, नियमित backups, मजबूत admin password आणि स्वतंत्र वापरकर्ता/भूमिका व्यवस्थापन तपासून घ्या.
- लॉगिन token ब्राउझरच्या local storage मध्ये ठेवला जातो; सार्वजनिक/सामायिक संगणकावर वापरल्यानंतर बाहेर पडा.
- या वातावरणात Windows 10/11 वर प्रत्यक्ष end-to-end run शक्य नसल्याने तुमच्या संगणकावर अंतिम चाचणी आवश्यक आहे.
