; Instalador de Mini Keyboard (NSIS, en español).
; Se instala solo para el usuario actual: no pide permisos de administrador.

Unicode true
SetCompressor /SOLID lzma
RequestExecutionLevel user

!define APPNAME   "Mini Keyboard"
!define EXENAME   "MiniKeyboard.exe"
!define VERSION   "2.1.2"
!define UNINSTKEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\MiniKeyboard"

Name "${APPNAME}"
OutFile "..\out\MiniKeyboard-Instalador-${VERSION}.exe"
InstallDir "$LOCALAPPDATA\Programs\Mini Keyboard"
InstallDirRegKey HKCU "Software\MiniKeyboard" "InstallDir"
BrandingText "Mini Keyboard ${VERSION}"

VIProductVersion "2.1.2.0"
VIAddVersionKey /LANG=1034 "ProductName" "${APPNAME}"
VIAddVersionKey /LANG=1034 "FileDescription" "Instalador de Mini Keyboard"
VIAddVersionKey /LANG=1034 "FileVersion" "${VERSION}"
VIAddVersionKey /LANG=1034 "ProductVersion" "${VERSION}"
VIAddVersionKey /LANG=1034 "LegalCopyright" ""

!include "MUI2.nsh"

!define MUI_ICON "..\app.ico"
!define MUI_UNICON "..\app.ico"
!define MUI_WELCOMEFINISHPAGE_BITMAP "lateral.bmp"
!define MUI_UNWELCOMEFINISHPAGE_BITMAP "lateral.bmp"
!define MUI_HEADERIMAGE
!define MUI_HEADERIMAGE_RIGHT
!define MUI_HEADERIMAGE_BITMAP "cabecera.bmp"
!define MUI_ABORTWARNING

!define MUI_WELCOMEPAGE_TITLE "Instalar Mini Keyboard"
!define MUI_WELCOMEPAGE_TEXT "Configurador para tu mini teclado de macros de 12 teclas y 2 ruedas.$\r$\n$\r$\nSe instala solo para tu usuario y no necesita permisos de administrador.$\r$\n$\r$\nPulsa Siguiente para continuar."
!define MUI_FINISHPAGE_RUN "$INSTDIR\${EXENAME}"
!define MUI_FINISHPAGE_RUN_TEXT "Abrir Mini Keyboard ahora"

!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_COMPONENTS
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH

!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES

!insertmacro MUI_LANGUAGE "Spanish"

; ---- Cerrar el programa si está abierto (también si está junto al reloj) ----
!macro CloseApp
  nsExec::Exec 'taskkill /F /IM "${EXENAME}"'
  Pop $0
  Sleep 400
!macroend

Section "Mini Keyboard (obligatorio)" SecMain
  SectionIn RO
  !insertmacro CloseApp
  SetOutPath "$INSTDIR"
  File "..\out\MiniKeyboard.exe"

  CreateDirectory "$SMPROGRAMS"
  CreateShortCut "$SMPROGRAMS\Mini Keyboard.lnk" "$INSTDIR\${EXENAME}" "" "$INSTDIR\${EXENAME}" 0

  WriteUninstaller "$INSTDIR\Desinstalar.exe"
  WriteRegStr HKCU "Software\MiniKeyboard" "InstallDir" "$INSTDIR"
  WriteRegStr HKCU "${UNINSTKEY}" "DisplayName" "${APPNAME}"
  WriteRegStr HKCU "${UNINSTKEY}" "DisplayVersion" "${VERSION}"
  WriteRegStr HKCU "${UNINSTKEY}" "DisplayIcon" "$INSTDIR\${EXENAME},0"
  WriteRegStr HKCU "${UNINSTKEY}" "Publisher" "Mini Keyboard"
  WriteRegStr HKCU "${UNINSTKEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "${UNINSTKEY}" "UninstallString" '"$INSTDIR\Desinstalar.exe"'
  WriteRegStr HKCU "${UNINSTKEY}" "QuietUninstallString" '"$INSTDIR\Desinstalar.exe" /S'
  WriteRegDWORD HKCU "${UNINSTKEY}" "NoModify" 1
  WriteRegDWORD HKCU "${UNINSTKEY}" "NoRepair" 1
  WriteRegDWORD HKCU "${UNINSTKEY}" "EstimatedSize" 400
SectionEnd

Section "Acceso directo en el escritorio" SecDesktop
  CreateShortCut "$DESKTOP\Mini Keyboard.lnk" "$INSTDIR\${EXENAME}" "" "$INSTDIR\${EXENAME}" 0
SectionEnd

Section /o "Iniciar con Windows (junto al reloj)" SecStartup
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "MiniKeyboard" '"$INSTDIR\${EXENAME}" --segundo-plano'
SectionEnd

LangString DESC_Main ${LANG_SPANISH} "El programa para configurar el teclado."
LangString DESC_Desktop ${LANG_SPANISH} "Pone un icono de Mini Keyboard en el escritorio."
LangString DESC_Startup ${LANG_SPANISH} "Abre Mini Keyboard junto al reloj al encender el PC. Hace falta para las acciones (abrir programas, webs, volumen de una aplicación). Se puede cambiar luego desde el programa."

!insertmacro MUI_FUNCTION_DESCRIPTION_BEGIN
  !insertmacro MUI_DESCRIPTION_TEXT ${SecMain} $(DESC_Main)
  !insertmacro MUI_DESCRIPTION_TEXT ${SecDesktop} $(DESC_Desktop)
  !insertmacro MUI_DESCRIPTION_TEXT ${SecStartup} $(DESC_Startup)
!insertmacro MUI_FUNCTION_DESCRIPTION_END

Section "Uninstall"
  !insertmacro CloseApp
  Delete "$INSTDIR\${EXENAME}"
  Delete "$INSTDIR\Desinstalar.exe"
  RMDir "$INSTDIR"
  Delete "$SMPROGRAMS\Mini Keyboard.lnk"
  Delete "$DESKTOP\Mini Keyboard.lnk"
  DeleteRegValue HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "MiniKeyboard"
  DeleteRegKey HKCU "${UNINSTKEY}"
  DeleteRegKey HKCU "Software\MiniKeyboard"
  ; Los perfiles (en %APPDATA%\MiniKeyboard) se conservan por si vuelves a instalarlo.
SectionEnd
