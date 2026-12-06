''' <summary>
''' 存档数据包管理：扫描指定存档的 datapacks 目录，列出 .zip / .zip.disabled 数据包，
''' 支持搜索、排序、启用/禁用（重命名加/去 .disabled 后缀）、删除（回收站/永久）、安装 zip。
''' 移植自 PCL CE 的 PageInstanceSavesDatapack，按原版 VB/WPF 框架重写。
''' </summary>
Public Class PageInstanceDatapack
    Implements IRefreshable

#Region "字段与状态"

    ''' <summary>目标存档文件夹路径，由存档页在跳转前设置。</summary>
    Public Shared TargetSaveFolder As String = ""

    Private Class PackEntry
        Public Property Path As String
        Public Property Name As String
        Public Property Enabled As Boolean
        Public Property IsFolder As Boolean
        Public Property ModifyTime As Date
    End Class

    Private Enum PackSort
        Name = 0
        Status = 1
        ModifyTime = 2
    End Enum

    Private AllPacks As New List(Of PackEntry)
    Private ShownPacks As New List(Of PackEntry)
    Private SortMode As PackSort = PackSort.Name
    Private IsLoading As Boolean = False

    Private ReadOnly Property DataPacksPath As String
        Get
            If String.IsNullOrEmpty(TargetSaveFolder) Then Return ""
            Return Path.Combine(TargetSaveFolder, "datapacks")
        End Get
    End Property

#End Region

#Region "页面生命周期"

    Private Sub PageInstanceDatapack_Loaded(sender As Object, e As RoutedEventArgs) Handles Me.Loaded
        UpdateHeader()
        Reload()
    End Sub

    Private Sub PageInstanceDatapack_PageEnter() Handles Me.PageEnter
        If IsLoaded Then
            UpdateHeader()
            Reload()
        End If
    End Sub

    Public Sub Refresh() Implements IRefreshable.Refresh
        If IsLoaded Then Reload()
    End Sub

    Private Sub UpdateHeader()
        Dim SaveName As String = "存档数据包"
        If Not String.IsNullOrEmpty(TargetSaveFolder) AndAlso Directory.Exists(TargetSaveFolder) Then
            SaveName = "数据包 · " & New DirectoryInfo(TargetSaveFolder).Name
        End If
        LabSaveName.Text = SaveName
        LabSavePath.Text = If(DataPacksPath, "（未指定存档，请从存档管理页进入）")
    End Sub

#End Region

#Region "列表加载"

    Friend Sub Reload()
        If IsLoading OrElse Not IsLoaded Then Return
        IsLoading = True
        PanLoad.Visibility = Visibility.Visible
        RunInThread(
        Sub()
            Dim Entries As New List(Of PackEntry)
            Try
                Dim Dir As String = DataPacksPath
                If Dir.Length > 0 AndAlso Directory.Exists(Dir) Then
                    'zip 型（含 .disabled）
                    For Each F As String In Directory.EnumerateFiles(Dir)
                        Dim FileName = Path.GetFileName(F)
                        Dim IsDisabled = FileName.EndsWith(".zip.disabled", StringComparison.OrdinalIgnoreCase)
                        Dim IsZip = FileName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)
                        If Not IsZip AndAlso Not IsDisabled Then Continue For
                        Dim Display = If(IsDisabled, FileName.Substring(0, FileName.Length - ".disabled".Length), FileName)
                        Entries.Add(New PackEntry With {
                            .Path = F,
                            .Name = Display,
                            .Enabled = Not IsDisabled,
                            .IsFolder = False,
                            .ModifyTime = SafeWriteTime(F)
                        })
                    Next
                    '文件夹型（MC 原生：文件夹即启用；此处仅列出，不做禁用）
                    For Each D As String In Directory.EnumerateDirectories(Dir)
                        Entries.Add(New PackEntry With {
                            .Path = D,
                            .Name = New DirectoryInfo(D).Name,
                            .Enabled = True,
                            .IsFolder = True,
                            .ModifyTime = SafeWriteTime(D)
                        })
                    Next
                End If
            Catch ex As Exception
                Logger.Error(ex, "加载数据包列表失败")
            Finally
                AllPacks = Entries
                IsLoading = False
                RunInUi(Sub() ApplyAndBuild())
            End Try
        End Sub)
    End Sub

    Private Sub ApplyAndBuild()
        PanLoad.Visibility = Visibility.Collapsed
        Dim Keyword As String = If(SearchBox.Text, "").Trim
        ShownPacks = If(Keyword <> "",
            AllPacks.Where(Function(e) e.Name.IndexOf(Keyword, StringComparison.OrdinalIgnoreCase) >= 0).ToList(),
            New List(Of PackEntry)(AllPacks))
        Select Case SortMode
            Case PackSort.Status
                ShownPacks.Sort(Function(a, b) If(a.Enabled = b.Enabled, String.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase), If(a.Enabled, -1, 1)))
            Case PackSort.ModifyTime
                ShownPacks.Sort(Function(a, b) b.ModifyTime.CompareTo(a.ModifyTime))
            Case Else
                ShownPacks.Sort(Function(a, b) String.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase))
        End Select
        PanList.Children.Clear()
        For Each Entry In ShownPacks
            PanList.Children.Add(CreateItem(Entry))
        Next
        PanEmpty.Visibility = If(AllPacks.Count = 0, Visibility.Visible, Visibility.Collapsed)
        PanListBack.Visibility = If(AllPacks.Count = 0, Visibility.Collapsed, Visibility.Visible)
    End Sub

    Private Function CreateItem(Entry As PackEntry) As MyListItem
        Dim Item As New MyListItem With {
            .SnapsToDevicePixels = True,
            .Type = MyListItem.CheckType.Clickable,
            .Title = Entry.Name,
            .Info = (If(Entry.Enabled, "已启用", "已禁用") & "    ") &
                    (If(Entry.IsFolder, "文件夹", "zip") & "    ") &
                    ("修改于 " & Entry.ModifyTime.ToString("yyyy-MM-dd HH:mm")),
            .Tag = Entry
        }
        AddHandler Item.Click, Sub(ss, ee) OpenPack(Entry)

        Dim BtnToggle As MyIconButton = Nothing
        If Not Entry.IsFolder Then
            BtnToggle = New MyIconButton With {.LogoScale = 1, .Logo = Logo.IconButtonEdit, .Tag = Entry}
            BtnToggle.ToolTip = If(Entry.Enabled, "禁用数据包", "启用数据包")
            AddHandler BtnToggle.Click, AddressOf TogglePack_Click
        End If

        Dim BtnOpen As New MyIconButton With {.LogoScale = 1.05, .Logo = Logo.IconButtonOpen, .Tag = Entry}
        BtnOpen.ToolTip = "打开所在目录"
        AddHandler BtnOpen.Click, Sub(ss, ee) OpenContainingFolder(Entry)

        Dim BtnDelete As New MyIconButton With {.LogoScale = 1, .Logo = Logo.IconButtonDelete, .Tag = Entry}
        BtnDelete.ToolTip = "删除"
        AddHandler BtnDelete.Click, AddressOf DeletePack_Click

        Dim Buttons As New List(Of MyIconButton)
        If BtnToggle IsNot Nothing Then Buttons.Add(BtnToggle)
        Buttons.Add(BtnOpen)
        Buttons.Add(BtnDelete)
        Item.Buttons = Buttons.ToArray()
        Return Item
    End Function

#End Region

#Region "操作"

    Private Sub OpenPack(Entry As PackEntry)
        OpenContainingFolder(Entry)
    End Sub

    Private Sub OpenContainingFolder(Entry As PackEntry)
        Try
            If File.Exists(Entry.Path) Then
                OpenExplorer(Path.GetDirectoryName(Entry.Path))
            ElseIf Directory.Exists(Entry.Path) Then
                OpenExplorer(Entry.Path)
            End If
        Catch ex As Exception
            Logger.Warn(ex, "打开数据包目录失败")
        End Try
    End Sub

    Private Sub TogglePack_Click(sender As Object, e As EventArgs)
        Dim Entry = CType(CType(sender, MyIconButton).Tag, PackEntry)
        If Entry Is Nothing OrElse Entry.IsFolder Then Return
        Try
            Dim NewPath As String
            If Entry.Enabled Then
                NewPath = Entry.Path & ".disabled"
            Else
                If Entry.Path.EndsWith(".disabled", StringComparison.OrdinalIgnoreCase) Then
                    NewPath = Entry.Path.Substring(0, Entry.Path.Length - ".disabled".Length)
                Else
                    Return
                End If
            End If
            If File.Exists(NewPath) Then
                Hint("目标文件已存在，无法切换状态", HintType.Red)
                Return
            End If
            File.Move(Entry.Path, NewPath)
            Hint(If(Entry.Enabled, "已禁用数据包", "已启用数据包"), HintType.Green)
            Reload()
        Catch ex As Exception
            Logger.Error(ex, "切换数据包状态失败：" & Entry.Path)
            Hint("操作失败：" & ex.Message, HintType.Red)
        End Try
    End Sub

    Private Sub DeletePack_Click(sender As Object, e As EventArgs)
        Dim Entry = CType(CType(sender, MyIconButton).Tag, PackEntry)
        If Entry Is Nothing Then Return
        Dim ToBin As Boolean = MyMsgBox($"确定要删除数据包「{Entry.Name}」吗？{vbCrLf}选择「移入回收站」可恢复，选择「永久删除」不可恢复。",
                                        "删除数据包", "移入回收站", "永久删除", "取消", IsWarn:=True)
        If ToBin <> 1 AndAlso ToBin <> 2 Then Return
        Try
            FileUtils.Delete(Entry.Path, ToBin = 1)
            Hint("已删除数据包：" & Entry.Name, HintType.Green)
            Reload()
        Catch ex As Exception
            Logger.Error(ex, "删除数据包失败：" & Entry.Path)
            Hint("删除失败：" & ex.Message, HintType.Red)
        End Try
    End Sub

#End Region

#Region "按钮事件"

    Private Sub SearchBox_TextChanged() Handles SearchBox.TextChanged
        If IsLoaded AndAlso Not IsLoading Then ApplyAndBuild()
    End Sub

    Private Sub BtnSort_Click(sender As Object, e As MouseButtonEventArgs) Handles BtnSort.Click
        SortMode = CType((CInt(SortMode) + 1) Mod 3, PackSort)
        BtnSort.Text = "排序：" & SortName(SortMode)
        If IsLoaded AndAlso Not IsLoading Then ApplyAndBuild()
    End Sub

    Private Sub BtnRefresh_Click(sender As Object, e As MouseButtonEventArgs) Handles BtnRefresh.Click
        Reload()
    End Sub

    Private Sub BtnOpenFolder_Click(sender As Object, e As MouseButtonEventArgs) Handles BtnOpenFolder.Click
        Dim Dir As String = DataPacksPath
        If Dir.Length = 0 Then Return
        Try
            If Not Directory.Exists(Dir) Then Directory.CreateDirectory(Dir)
            OpenExplorer(Dir)
        Catch ex As Exception
            Hint("打开目录失败：" & ex.Message, HintType.Red)
        End Try
    End Sub

    Private Sub BtnImport_Click(sender As Object, e As MouseButtonEventArgs) Handles BtnImport.Click, BtnEmptyImport.Click
        Dim Files = Dialogs.SelectFile("选择数据包压缩包", False, filter:={({"zip"}, "数据包文件")})
        If Files Is Nothing OrElse Files.Count = 0 Then Return
        Dim Dir As String = DataPacksPath
        If Dir.Length = 0 Then Return
        Dim Count = 0
        For Each F As String In Files
            Try
                If Not File.Exists(F) Then Continue For
                If Not Directory.Exists(Dir) Then Directory.CreateDirectory(Dir)
                Dim Target = Path.Combine(Dir, Path.GetFileName(F))
                If File.Exists(Target) Then Target = Path.Combine(Dir, Path.GetFileNameWithoutExtension(F) & "_" & Date.Now.ToString("HHmmss") & ".zip")
                FileUtils.Copy(F, Target)
                Count += 1
            Catch ex As Exception
                Logger.Warn(ex, "安装数据包失败：" & F)
            End Try
        Next
        Hint(If(Count > 0, "已安装 " & Count & " 个数据包", "安装失败"), If(Count > 0, HintType.Green, HintType.Red))
        Reload()
    End Sub

#End Region

#Region "工具"

    Private Shared Function SafeWriteTime(P As String) As Date
        Try
            Return File.GetLastWriteTime(P)
        Catch
            Return Date.MinValue
        End Try
    End Function

    Private Shared Function SortName(Mode As PackSort) As String
        Select Case Mode
            Case PackSort.Status
                Return "状态"
            Case PackSort.ModifyTime
                Return "修改时间"
            Case Else
                Return "名称"
        End Select
    End Function

#End Region

End Class
