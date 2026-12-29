; installer/SimplePhotoManager.nsi - NSIS 3 script for the Windows installer (PHOTO-5.3, PHOTO-5.11).
;
; Built by bin/build.sh right after the zip, with makensis on Linux (WSL), so nightly and build-pr-<n> ship a
; Setup.exe next to the zip. bin/build.sh passes:
;   -DBuildName=...    name of the zip without .zip, e.g. SimplePhotoManager-1.0.0-dev.123-abc1234-win-x64
;   -DAppVersion=...   FileVersion of the exe, X.Y.Z.<commit count> (docs/architecture.md section 11)
;   -DInfoVersion=...  full version string, e.g. 1.0.0-dev.123+abc1234
;   -DFileList=...     artifacts/installer-files.nsh: one AppDir/AppFile line per folder and file of
;                      artifacts/publish/win-x64, written by bin/build.sh
;   -DOutDir=...       folder for the setup file; its name is BuildName with -win-x64 changed to -Setup
;
; Rules kept here (docs/architecture.md section 5.3, section 9):
; - Per user install, no administrator rights, in %LOCALAPPDATA%\Programs\SimplePhotoManager.
; - After the files are copied, "SimplePhotoManager.exe --register" adds "Open with"; on uninstall,
;   "--unregister" runs before any file is removed.
; - installed.txt next to the exe makes the app use the real data folder instead of the -Dev one.
; - Neither upgrade nor uninstall touches %APPDATA%\SimplePhotoManager, the photo folders or .photo: the only files
;   ever deleted are the ones named in uninstall.lst, which lists exactly what this installer copied.
;   There is no RMDir /r anywhere in this file, on purpose.
;
; Keep this file ASCII.

Unicode true
ManifestDPIAware true
ManifestSupportedOS all
RequestExecutionLevel user
SetCompressor /SOLID lzma

!macro RequireDefine NAME
  !ifndef ${NAME}
    !error "Missing -D${NAME}=...: build the installer with bin/build.sh."
  !endif
!macroend
!insertmacro RequireDefine BuildName
!insertmacro RequireDefine AppVersion
!insertmacro RequireDefine InfoVersion
!insertmacro RequireDefine FileList
!insertmacro RequireDefine OutDir

!define AppName "Simple Photo Manager"
!define AppExe "SimplePhotoManager.exe"
; Never change UninstKey: installing a new version over an old one relies on it.
!define UninstKey "Software\Microsoft\Windows\CurrentVersion\Uninstall\SimplePhotoManager"
; Uninstall key of the Inno Setup installer of PHOTO-5.3 (AppId {6F0E2B6C-...}), removed before installing.
!define InnoUninstKey "Software\Microsoft\Windows\CurrentVersion\Uninstall\{6F0E2B6C-9A43-4C57-8D2E-3B1F5A7C9E41}_is1"
!define ListName "uninstall.lst"
!define UninstallerName "uninstall.exe"
!searchreplace SetupName "${BuildName}" "-win-x64" "-Setup"

Name "${AppName}"
Caption "${AppName} ${InfoVersion} Setup"
UninstallCaption "${AppName} Uninstall"
OutFile "${OutDir}/${SetupName}.exe"
InstallDir "$LOCALAPPDATA\Programs\SimplePhotoManager"
BrandingText "${AppName} ${InfoVersion}"
ShowInstDetails show
ShowUninstDetails show

!include MUI2.nsh
!include LogicLib.nsh
!include FileFunc.nsh
!include x64.nsh
!include WinVer.nsh

!define MUI_ICON "${__FILEDIR__}/../src/SimplePhotoManager.App/Assets/app.ico"
!define MUI_UNICON "${__FILEDIR__}/../src/SimplePhotoManager.App/Assets/app.ico"
!define MUI_ABORTWARNING

!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_INSTFILES
!define MUI_FINISHPAGE_RUN "$INSTDIR\${AppExe}"
!define MUI_FINISHPAGE_RUN_TEXT "Open ${AppName}"
; The second check box of the finish page makes the optional desktop shortcut, off by default.
!define MUI_FINISHPAGE_SHOWREADME ""
!define MUI_FINISHPAGE_SHOWREADME_TEXT "Create a desktop shortcut"
!define MUI_FINISHPAGE_SHOWREADME_NOTCHECKED
!define MUI_FINISHPAGE_SHOWREADME_FUNCTION CreateDesktopShortcut
!insertmacro MUI_PAGE_FINISH

!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES

!insertmacro MUI_LANGUAGE "English"

VIProductVersion "${AppVersion}"
VIFileVersion "${AppVersion}"
VIAddVersionKey "ProductName" "${AppName}"
VIAddVersionKey "ProductVersion" "${InfoVersion}"
VIAddVersionKey "FileVersion" "${AppVersion}"
VIAddVersionKey "FileDescription" "${AppName} Setup"
VIAddVersionKey "CompanyName" "${AppName}"
VIAddVersionKey "LegalCopyright" "${AppName}"

Var ListFile

; Lines of the file list from bin/build.sh. Every copied file is written to uninstall.lst; folders are written after
; all files, deepest first, with a trailing backslash, so the uninstaller can remove them once they are empty.
!macro AppDir REL
  CreateDirectory "$INSTDIR\${REL}"
!macroend
!macro AppFile REL SRC
  File "/oname=${REL}" "${SRC}"
  FileWrite $ListFile "${REL}$\r$\n"
!macroend
!macro AppDirEntry REL
  FileWrite $ListFile "${REL}\$\r$\n"
!macroend

; Waits until the app is closed: Windows refuses to open a running exe for writing. Aborts if the user gives up.
!macro DefineWaitAppClosed UN
Function ${UN}WaitAppClosed
  Push $0
  ${Do}
    ${IfNot} ${FileExists} "$INSTDIR\${AppExe}"
      ${Break}
    ${EndIf}
    ClearErrors
    FileOpen $0 "$INSTDIR\${AppExe}" a
    ${IfNot} ${Errors}
      FileClose $0
      ${Break}
    ${EndIf}
    MessageBox MB_RETRYCANCEL|MB_ICONEXCLAMATION "${AppName} is running.$\r$\nClose it, then click Retry." \
      /SD IDCANCEL IDRETRY retry
    Abort "${AppName} is still running."
    retry:
  ${Loop}
  Pop $0
FunctionEnd
!macroend
!insertmacro DefineWaitAppClosed ""
!insertmacro DefineWaitAppClosed "un."

; Deletes every file named in uninstall.lst, then every folder named there if it is empty, then the list itself.
; Data the app creates (settings, presets, import history) lives in %APPDATA%, never in $INSTDIR, and photos are
; never listed, so nothing but program files can go. A line that could point outside $INSTDIR is skipped.
!macro DefineRemoveListedFiles UN
Function ${UN}RemoveListedFiles
  Push $0
  Push $1
  Push $2
  Push $3
  Push $4
  ClearErrors
  FileOpen $0 "$INSTDIR\${ListName}" r
  ${IfNot} ${Errors}
    ${Do}
      ClearErrors
      FileRead $0 $1
      ${If} ${Errors}
        ${Break}
      ${EndIf}
      ${Do}
        StrCpy $2 $1 1 -1
        ${If} $2 == "$\r"
        ${OrIf} $2 == "$\n"
          StrCpy $1 $1 -1
        ${Else}
          ${Break}
        ${EndIf}
      ${Loop}
      ; Skip empty lines, absolute paths, drive letters and "..".
      StrCpy $2 $1 1
      ${If} $1 == ""
      ${OrIf} $2 == "\"
      ${OrIf} $2 == "/"
        ${Continue}
      ${EndIf}
      StrCpy $3 0
      StrCpy $4 ""
      ${Do}
        StrCpy $2 $1 2 $3
        ${If} $2 == ""
          ${Break}
        ${EndIf}
        ${If} $2 == ".."
          StrCpy $4 "skip"
          ${Break}
        ${EndIf}
        StrCpy $2 $2 1
        ${If} $2 == ":"
          StrCpy $4 "skip"
          ${Break}
        ${EndIf}
        IntOp $3 $3 + 1
      ${Loop}
      ${If} $4 == "skip"
        ${Continue}
      ${EndIf}
      StrCpy $2 $1 1 -1
      ${If} $2 == "\"
        StrCpy $1 $1 -1
        RMDir "$INSTDIR\$1"
      ${Else}
        Delete "$INSTDIR\$1"
      ${EndIf}
    ${Loop}
    FileClose $0
    Delete "$INSTDIR\${ListName}"
  ${EndIf}
  Pop $4
  Pop $3
  Pop $2
  Pop $1
  Pop $0
FunctionEnd
!macroend
!insertmacro DefineRemoveListedFiles ""
!insertmacro DefineRemoveListedFiles "un."

Function .onInit
  ${IfNot} ${RunningX64}
  ${OrIfNot} ${AtLeastWin10}
    MessageBox MB_OK|MB_ICONSTOP "${AppName} needs 64-bit Windows 10 or later." /SD IDOK
    Abort
  ${EndIf}
  SetShellVarContext current
FunctionEnd

Function un.onInit
  SetShellVarContext current
FunctionEnd

; Runs the uninstaller of an earlier Inno Setup install, so only one entry stays in Programs and Features. It runs
; that program's own uninstall, which also calls --unregister and keeps the app data.
Function RemoveInnoCopy
  Push $0
  Push $1
  ReadRegStr $0 HKCU "${InnoUninstKey}" "UninstallString"
  ${If} $0 != ""
    DetailPrint "Removing the earlier Inno Setup install..."
    ExecWait '$0 /VERYSILENT /SUPPRESSMSGBOXES /NORESTART' $1
    ; The key is gone once that uninstall worked (it also stays when the program could not be started).
    ReadRegStr $0 HKCU "${InnoUninstKey}" "UninstallString"
    ${If} $0 != ""
      MessageBox MB_OK|MB_ICONEXCLAMATION \
        "The earlier ${AppName} install could not be removed.$\r$\nRemove it in Settings > Apps after this setup." \
        /SD IDOK
    ${EndIf}
  ${EndIf}
  Pop $1
  Pop $0
FunctionEnd

Function CreateDesktopShortcut
  CreateShortcut "$DESKTOP\${AppName}.lnk" "$INSTDIR\${AppExe}"
FunctionEnd

Section "Install"
  Call WaitAppClosed
  Call RemoveInnoCopy
  ; Upgrade: remove what the previous version copied, so uninstall.lst always matches the files on disk and files
  ; dropped by the new version do not linger. This only deletes files from the old list (see RemoveListedFiles).
  Call RemoveListedFiles
  ; Debug-only files shipped by builds before PHOTO-5.15. A copy whose uninstall.lst is missing could still hold
  ; them; these fixed names are program files, never user data.
  Delete "$INSTDIR\libSkiaSharp.pdb"
  Delete "$INSTDIR\libHarfBuzzSharp.pdb"
  Delete "$INSTDIR\Microsoft.DiaSymReader.Native.amd64.dll"
  Delete "$INSTDIR\mscordaccore.dll"
  Delete "$INSTDIR\mscordaccore_amd64_amd64_*.dll"
  Delete "$INSTDIR\mscordbi.dll"
  Delete "$INSTDIR\createdump.exe"

  SetOutPath "$INSTDIR"
  ClearErrors
  FileOpen $ListFile "$INSTDIR\${ListName}" w
  ${If} ${Errors}
    Abort "Cannot write $INSTDIR\${ListName}."
  ${EndIf}
  !include "${FileList}"
  ; Marks this copy as installed, so the app uses %APPDATA%\SimplePhotoManager (PHOTO-1.11).
  !insertmacro AppFile "installed.txt" "${__FILEDIR__}/installed.txt"
  FileClose $ListFile

  WriteUninstaller "$INSTDIR\${UninstallerName}"
  CreateShortcut "$SMPROGRAMS\${AppName}.lnk" "$INSTDIR\${AppExe}"

  WriteRegStr HKCU "${UninstKey}" "DisplayName" "${AppName}"
  WriteRegStr HKCU "${UninstKey}" "DisplayVersion" "${InfoVersion}"
  WriteRegStr HKCU "${UninstKey}" "DisplayIcon" "$INSTDIR\${AppExe}"
  WriteRegStr HKCU "${UninstKey}" "Publisher" "${AppName}"
  WriteRegStr HKCU "${UninstKey}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "${UninstKey}" "UninstallString" '"$INSTDIR\${UninstallerName}"'
  WriteRegStr HKCU "${UninstKey}" "QuietUninstallString" '"$INSTDIR\${UninstallerName}" /S'
  WriteRegDWORD HKCU "${UninstKey}" "NoModify" 1
  WriteRegDWORD HKCU "${UninstKey}" "NoRepair" 1
  ${GetSize} "$INSTDIR" "/S=0K" $0 $1 $2
  WriteRegDWORD HKCU "${UninstKey}" "EstimatedSize" $0

  ; Registers "Open with" once every file is in place, so the entries point to the new exe after an upgrade too.
  DetailPrint "Adding ${AppName} to Open with..."
  nsExec::Exec '"$INSTDIR\${AppExe}" --register'
  Pop $0
  ${If} $0 != 0
    MessageBox MB_OK|MB_ICONEXCLAMATION \
      "${AppName} could not add itself to $\"Open with$\" (code $0).$\r$\nThe app still works; run setup again to retry." \
      /SD IDOK
  ${EndIf}
SectionEnd

Section "Uninstall"
  Call un.WaitAppClosed
  ; Removes the "Open with" entries before the exe that knows how to remove them is deleted.
  DetailPrint "Removing ${AppName} from Open with..."
  nsExec::Exec '"$INSTDIR\${AppExe}" --unregister'
  Pop $0
  Call un.RemoveListedFiles
  Delete "$INSTDIR\${UninstallerName}"
  Delete "$SMPROGRAMS\${AppName}.lnk"
  Delete "$DESKTOP\${AppName}.lnk"
  ; Only removed when empty: anything the user put there stays.
  RMDir "$INSTDIR"
  DeleteRegKey HKCU "${UninstKey}"
SectionEnd
