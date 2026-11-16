' ==========================================================================
' Story Editor JSON panel - standalone window launcher (double-click this)
'
' Starts start-panel-app.ps1 hidden in the background:
'   - no black console window stays on screen
'   - panel opens in an Edge/Chrome app window (no address bar)
'   - closing the window stops the local node server automatically
'
' If this file is blocked by antivirus, run start-panel-app.cmd instead.
' ==========================================================================
Option Explicit

Dim shell, fso, baseDir, ps1
Set shell = CreateObject("WScript.Shell")
Set fso = CreateObject("Scripting.FileSystemObject")

baseDir = fso.GetParentFolderName(WScript.ScriptFullName)
ps1 = baseDir & "\start-panel-app.ps1"

If Not fso.FileExists(ps1) Then
  MsgBox "start-panel-app.ps1 was not found next to this file." & vbCrLf & vbCrLf & _
         "Please keep start-panel-app.vbs and start-panel-app.ps1 in the same folder.", _
         vbCritical, "Story Editor"
  WScript.Quit 1
End If

shell.Run "powershell.exe -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File """ & ps1 & """", 0, False
