Imports System.IO
Imports System.Text

Partial Class PageInstanceSavesInfo
    Inherits MyPageRight
    Implements IRefreshable

    ''' <summary>由存档页跳转时设置：目标存档文件夹路径。</summary>
    Public Shared TargetSaveFolder As String = ""

    Private CurrentFolder As String = ""
    Private IsSyncing As Boolean = False
    Private ComboMode As MyComboBox = Nothing
    Private ComboDifficulty As MyComboBox = Nothing
    Private CheckAllowCommands As MyCheckBox = Nothing
    Private CheckLockDifficulty As MyCheckBox = Nothing

    Private Sub PageInstanceSavesInfo_Loaded(sender As Object, e As RoutedEventArgs) Handles Me.Loaded
        Refresh()
    End Sub

    Private Sub PageInstanceSavesInfo_PageEnter() Handles Me.PageEnter
        Refresh()
    End Sub

    Public Sub Refresh() Implements IRefreshable.Refresh
        ReloadInfo()
    End Sub

    Private Sub BtnRetry_Click(sender As Object, e As RoutedEventArgs) Handles BtnRetry.Click
        ReloadInfo()
    End Sub

    ''' <summary>读取并渲染存档信息。</summary>
    Private Sub ReloadInfo()
        Dim Folder = If(String.IsNullOrEmpty(TargetSaveFolder), CurrentFolder, TargetSaveFolder)
        If String.IsNullOrEmpty(Folder) OrElse Not Directory.Exists(Folder) Then
            ShowError("存档文件夹不存在或未提供")
            Return
        End If
        CurrentFolder = Folder
        Try
            Dim Data = ModNbtFull.ReadLevelData(Folder)
            RenderInfo(Data)
            PanError.Visibility = Visibility.Collapsed
            PanAllBack.Visibility = Visibility.Visible
            PanLoad.Visibility = Visibility.Collapsed
        Catch ex As Exception
            ShowError(ex.Message)
        End Try
    End Sub

    Private Sub ShowError(Message As String)
        LabError.Text = Message
        PanError.Visibility = Visibility.Visible
        PanAllBack.Visibility = Visibility.Collapsed
        PanLoad.Visibility = Visibility.Collapsed
    End Sub

    ''' <summary>渲染信息展示区与设置区。</summary>
    Private Sub RenderInfo(Data As ModNbtFull.NbtTag)
        IsSyncing = True
        Try
            PanInfoRows.Children.Clear()
            PanSettingsRows.Children.Clear()

            Dim LevelName = Data.GetString("LevelName", New DirectoryInfo(CurrentFolder).Name)
            Dim Seed = Data.GetLong("RandomSeed", 0L)
            Dim GameType = Data.GetInteger("GameType", 0)
            Dim IsHardcore = (Data.GetByte("hardcore", 0) = 1)
            Dim DataVersion = Data.GetInteger("DataVersion", 0)
            Dim LastPlayed = Data.GetLong("LastPlayed", 0L)
            Dim PlayTime = Data.GetLong("Time", 0L)
            Dim SpawnX = Data.GetInteger("SpawnX", 0)
            Dim SpawnY = Data.GetInteger("SpawnY", 0)
            Dim SpawnZ = Data.GetInteger("SpawnZ", 0)

            Dim VersionName = ""
            Dim VersionNode = Data.GetChild("Version")
            If VersionNode IsNot Nothing Then VersionName = VersionNode.GetString("Name", "")

            LabTitle.Text = If(LevelName, "存档详情")

            '展示字段
            AddInfoRow("世界名称", If(LevelName, "未知"))
            AddInfoRow("游戏版本", If(VersionName = "", "未知（数据版本 " & DataVersion & "）", VersionName & "（" & DataVersion & "）"))
            AddSeedRow("世界种子", If(Seed = 0L, "（1.16 之前或无种子）", Seed.ToString))
            AddInfoRow("游戏模式", ModeName(GameType, IsHardcore))
            AddInfoRow("游戏难度", DifficultyText(Data))
            AddInfoRow("累计游戏时间", FormatTicks(PlayTime))
            AddInfoRow("最后游玩", FormatUnixMs(LastPlayed))
            AddInfoRow("出生点", SpawnX & " / " & SpawnY & " / " & SpawnZ)

            '设置区说明
            PanSettingsRows.Children.Add(New TextBlock With {
                .Text = "修改会写入 level.dat，建议先关闭游戏。原文件会备份为 level.dat.pclbak。",
                .TextWrapping = TextWrapping.Wrap, .FontSize = 12, .Margin = New Thickness(0, 0, 0, 12)})

            '作弊命令（byte 字段，安全）
            Dim AllowCommands = (Data.GetByte("AllowCommands", 0) = 1)
            CheckAllowCommands = New MyCheckBox With {.Content = "允许作弊命令", .Checked = AllowCommands, .Margin = New Thickness(0, 0, 0, 8)}
            PanSettingsRows.Children.Add(CheckAllowCommands)
            AddHandler CheckAllowCommands.Change, AddressOf Setting_Changed2

            '难度（4 档）
            Dim DiffRow As New StackPanel With {.Orientation = Orientation.Horizontal, .Margin = New Thickness(0, 0, 0, 8)}
            DiffRow.Children.Add(New TextBlock With {.Text = "游戏难度", .VerticalAlignment = VerticalAlignment.Center, .Width = 90})
            ComboDifficulty = New MyComboBox With {.Width = 130}
            For Each D In {"和平", "简单", "普通", "困难"}
                ComboDifficulty.Items.Add(New MyComboBoxItem With {.Content = D})
            Next
            ComboDifficulty.SelectedIndex = Math.Max(0, DifficultyIndex(Data))
            DiffRow.Children.Add(ComboDifficulty)
            PanSettingsRows.Children.Add(DiffRow)
            AddHandler ComboDifficulty.SelectionChanged, AddressOf Setting_Changed

            '难度锁定（仅非极限模式）
            If Not IsHardcore Then
                Dim IsLocked = ReadDifficultyLocked(Data)
                CheckLockDifficulty = New MyCheckBox With {.Content = "锁定难度", .Checked = IsLocked, .Margin = New Thickness(0, 0, 0, 12)}
                PanSettingsRows.Children.Add(CheckLockDifficulty)
                AddHandler CheckLockDifficulty.Change, AddressOf Setting_Changed2
            Else
                CheckLockDifficulty = Nothing
            End If

            '保存按钮
            Dim BtnSave As New MyButton With {.Text = "保存设置", .MinWidth = 120, .Padding = New Thickness(13, 0, 13, 0), .HorizontalAlignment = HorizontalAlignment.Left, .ColorType = MyButton.ColorState.Highlight}
            AddHandler BtnSave.Click, AddressOf BtnSave_Click
            PanSettingsRows.Children.Add(BtnSave)

            '版本提示
            If DataVersion > 0 AndAlso DataVersion < 19133 Then
                PanSettingsRows.Children.Add(New TextBlock With {.Text = "提示：1.13 之前的旧存档，部分字段可能不可用。", .TextWrapping = TextWrapping.Wrap, .FontSize = 12, .Margin = New Thickness(0, 12, 0, 0), .Foreground = DirectCast(TryFindResource("ColorBrush3"), Brush)})
            End If
        Finally
            IsSyncing = False
        End Try
    End Sub

    Private Sub AddInfoRow(Key As String, Value As String)
        Dim Row As New Grid With {.Margin = New Thickness(0, 0, 0, 6)}
        Row.ColumnDefinitions.Add(New ColumnDefinition With {.Width = GridLength.Auto})
        Row.ColumnDefinitions.Add(New ColumnDefinition With {.Width = New GridLength(20)})
        Row.ColumnDefinitions.Add(New ColumnDefinition With {.Width = GridLength.Auto})
        Dim LabKey As New TextBlock With {.Text = Key, .Foreground = DirectCast(TryFindResource("ColorBrush3"), Brush), .VerticalAlignment = VerticalAlignment.Center}
        Grid.SetColumn(LabKey, 0)
        Row.Children.Add(LabKey)
        Dim LabValue As New TextBlock With {.Text = Value, .TextWrapping = TextWrapping.Wrap, .VerticalAlignment = VerticalAlignment.Center}
        Grid.SetColumn(LabValue, 2)
        Row.Children.Add(LabValue)
        PanInfoRows.Children.Add(Row)
    End Sub

    Private Sub AddSeedRow(Key As String, Value As String)
        AddInfoRow(Key, Value)
        If Value <> "（1.16 之前或无种子）" AndAlso Value <> "" Then
            Dim SeedRow As New StackPanel With {.Orientation = Orientation.Horizontal, .Margin = New Thickness(0, 0, 0, 6)}
            Dim BtnCopy As New MyButton With {.Text = "复制种子", .MinWidth = 90, .Padding = New Thickness(10, 0, 10, 0), .Margin = New Thickness(0, 0, 10, 0)}
            AddHandler BtnCopy.Click, Sub() ClipboardSet(Value, False)
            SeedRow.Children.Add(BtnCopy)
            Dim BtnChunkbase As New MyButton With {.Text = "Chunkbase 预览", .MinWidth = 120, .Padding = New Thickness(10, 0, 10, 0)}
            AddHandler BtnChunkbase.Click, Sub() OpenChunkbase(Value)
            SeedRow.Children.Add(BtnChunkbase)
            PanInfoRows.Children.Add(SeedRow)
        End If
    End Sub

    Private Sub OpenChunkbase(Seed As String)
        Try
            OpenWebsite("https://www.chunkbase.com/apps/biome-finder#seed=" & Seed & "&platform=java_1_21&dimension=overworld")
        Catch ex As Exception
            Hint("打开 Chunkbase 失败：" & ex.Message, HintType.Red)
        End Try
    End Sub

    Private Sub Setting_Changed(sender As Object, e As EventArgs)
        '仅用于提示用户点保存，不做即时写入（避免频繁重写 level.dat）
    End Sub

    Private Sub Setting_Changed2(sender As Object, user As Boolean)
        '复选框变更，不做即时写入
    End Sub

    ''' <summary>保存设置：完整读取 → 修改字段 → 原子写入；失败回滚备份。</summary>
    Private Sub BtnSave_Click(sender As Object, e As RoutedEventArgs)
        If IsSyncing Then Return
        If String.IsNullOrEmpty(CurrentFolder) Then Return
        Try
            Dim Root = ModNbtFull.ReadLevelRoot(CurrentFolder)
            Dim Data = Root.GetChild("Data")
            If Data Is Nothing Then Throw New IOException("level.dat 缺少 Data 标签")

            '作弊命令
            If CheckAllowCommands IsNot Nothing Then
                Data.SetOrAddByte("AllowCommands", If(CheckAllowCommands.Checked, 1, 0))
            End If

            '难度：旧版 Difficulty(byte) + 新版 difficulty_settings.difficulty(string) 同时更新（存在才写）
            If ComboDifficulty IsNot Nothing AndAlso ComboDifficulty.SelectedIndex >= 0 Then
                Dim Index = ComboDifficulty.SelectedIndex
                Data.SetOrAddByte("Difficulty", CByte(Index))
                Dim DiffSettings = Data.GetChild("difficulty_settings")
                If DiffSettings IsNot Nothing Then
                    DiffSettings.SetOrAddString("difficulty", New String() {"peaceful", "easy", "normal", "hard"}(Math.Min(Index, 3)))
                End If
            End If

            '难度锁定：写 difficulty_settings.locked(byte) 或旧版 DifficultyLocked(byte)
            If CheckLockDifficulty IsNot Nothing Then
                Dim LockByte As Byte = If(CheckLockDifficulty.Checked, 1, 0)
                Dim DiffSettings = Data.GetChild("difficulty_settings")
                If DiffSettings IsNot Nothing Then
                    DiffSettings.SetOrAddByte("locked", LockByte)
                Else
                    Data.SetOrAddByte("DifficultyLocked", LockByte)
                End If
            End If

            ModNbtFull.WriteLevelData(CurrentFolder, Root)
            Hint("存档设置已保存（原文件已备份为 level.dat.pclbak）", HintType.Green)
            ReloadInfo()
        Catch ex As Exception
            Try
                ModNbtFull.RestoreFromBackup(CurrentFolder)
            Catch
            End Try
            Hint("保存失败，已尝试回滚：" & ex.Message, HintType.Red)
        End Try
    End Sub

#Region "辅助"

    Private Function ModeName(GameType As Integer, Hardcore As Boolean) As String
        Dim Base As String = If(GameType = 0, "生存", If(GameType = 1, "创造", If(GameType = 2, "冒险", If(GameType = 3, "旁观", "未知(" & GameType & ")"))))
        Return If(Hardcore, Base & "（极限）", Base)
    End Function

    Private Function DifficultyText(Data As ModNbtFull.NbtTag) As String
        Dim DiffSettings = Data.GetChild("difficulty_settings")
        If DiffSettings IsNot Nothing Then
            Dim S = DiffSettings.GetString("difficulty", "")
            If S <> "" Then
                Select Case S.ToLowerInvariant()
                    Case "peaceful" : Return "和平"
                    Case "easy" : Return "简单"
                    Case "normal" : Return "普通"
                    Case "hard" : Return "困难"
                End Select
            End If
        End If
        Dim B = Data.GetByte("Difficulty", 255)
        If B <= 3 Then Return New String() {"和平", "简单", "普通", "困难"}(B)
        Return "未知"
    End Function

    Private Function DifficultyIndex(Data As ModNbtFull.NbtTag) As Integer
        Dim DiffSettings = Data.GetChild("difficulty_settings")
        If DiffSettings IsNot Nothing Then
            Select Case DiffSettings.GetString("difficulty", "").ToLowerInvariant()
                Case "peaceful" : Return 0
                Case "easy" : Return 1
                Case "normal" : Return 2
                Case "hard" : Return 3
            End Select
        End If
        Dim B = Data.GetByte("Difficulty", 255)
        If B <= 3 Then Return B
        Return 2
    End Function

    Private Function ReadDifficultyLocked(Data As ModNbtFull.NbtTag) As Boolean
        Dim DiffSettings = Data.GetChild("difficulty_settings")
        If DiffSettings IsNot Nothing Then Return (DiffSettings.GetByte("locked", 0) = 1)
        Return (Data.GetByte("DifficultyLocked", 0) = 1)
    End Function

    Private Function FormatTicks(Ticks As Long) As String
        If Ticks <= 0 Then Return "未知"
        Dim Seconds = Ticks \ 20
        Dim Days = Seconds \ 86400
        Dim Hours = (Seconds Mod 86400) \ 3600
        Dim Minutes = (Seconds Mod 3600) \ 60
        If Days > 0 Then Return Days & " 天 " & Hours & " 小时"
        If Hours > 0 Then Return Hours & " 小时 " & Minutes & " 分"
        Return Minutes & " 分 " & (Seconds Mod 60) & " 秒"
    End Function

    Private Function FormatUnixMs(Value As Long) As String
        If Value <= 0 Then Return "未知"
        Try
            Return DateTimeOffset.FromUnixTimeMilliseconds(Value).ToLocalTime.ToString("yyyy-MM-dd HH:mm:ss")
        Catch
            Return "未知"
        End Try
    End Function

#End Region

End Class
