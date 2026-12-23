Unicode true
SetCompressor lzma
Name "Terhon Zen"
OutFile "TerhonZen-Setup-1.0.20.exe"
InstallDir "$LOCALAPPDATA\TerhonZen"
RequestExecutionLevel user
Icon "/workspace/terhon-zen-windows/src/TerhonZen.Windows/Assets/terhon.ico"
UninstallIcon "/workspace/terhon-zen-windows/src/TerhonZen.Windows/Assets/terhon.ico"
VIProductVersion "1.0.20.0"
VIAddVersionKey "ProductName" "Terhon Zen"
VIAddVersionKey "FileVersion" "1.0.20"
VIAddVersionKey "CompanyName" "FARULEV"
VIAddVersionKey "FileDescription" "Terhon Zen Setup (with Offline AI)"
!include "MUI2.nsh"
!define MUI_ICON "/workspace/terhon-zen-windows/src/TerhonZen.Windows/Assets/terhon.ico"
!define MUI_UNICON "/workspace/terhon-zen-windows/src/TerhonZen.Windows/Assets/terhon.ico"
!define MUI_FINISHPAGE_RUN "$INSTDIR\TerhonZen.exe"
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "English"
!insertmacro MUI_LANGUAGE "Russian"
!define UK "Software\Microsoft\Windows\CurrentVersion\Uninstall\TerhonZen"

Section
  SetCompress auto
  SetOutPath "$INSTDIR"
  File /r "/workspace/terhon-zen-windows/build-installer/app/*"

  ; Store quantized GGUF weights uncompressed for fast build and fast installation
  SetCompress off
  SetOutPath "$INSTDIR\models"
  File "/oname=terhon-zen-offline.gguf" "/workspace/model-discovery/dl/q15.gguf"

  SetCompress auto
  SetOutPath "$INSTDIR"
  WriteUninstaller "$INSTDIR\Uninstall.exe"
  CreateShortcut "$SMPROGRAMS\Terhon Zen.lnk" "$INSTDIR\TerhonZen.exe"
  CreateShortcut "$DESKTOP\Terhon Zen.lnk" "$INSTDIR\TerhonZen.exe"
  WriteRegStr HKCU "${UK}" "DisplayName" "Terhon Zen"
  WriteRegStr HKCU "${UK}" "DisplayVersion" "1.0.20"
  WriteRegStr HKCU "${UK}" "Publisher" "FARULEV"
  WriteRegStr HKCU "${UK}" "DisplayIcon" "$INSTDIR\TerhonZen.exe"
  WriteRegStr HKCU "${UK}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "${UK}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
  WriteRegDWORD HKCU "${UK}" "NoModify" 1
  WriteRegDWORD HKCU "${UK}" "NoRepair" 1
SectionEnd

Section "Uninstall"
  Delete "$SMPROGRAMS\Terhon Zen.lnk"
  Delete "$DESKTOP\Terhon Zen.lnk"
  RMDir /r "$INSTDIR"
  DeleteRegKey HKCU "${UK}"
SectionEnd
