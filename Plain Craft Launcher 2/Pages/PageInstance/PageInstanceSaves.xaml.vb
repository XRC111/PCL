Imports System.IO

''' <summary>
''' 实例存档管理：扫描 saves 目录，展示世界列表，支持搜索/排序/打开/复制/删除到回收站/导入 zip/下载新存档。
''' 移植自 PCL CE 的 PageInstanceSaves，按原版 VB/WPF 框架重写。
''' </summary>
Public Class PageInstanceSaves
    Implements IRefreshable

#Region "字段与状态"

    Private Class SaveEntry
        Public Property FolderPath As String
        Public Property Title As String
        Public Property CreateTime As Date
        Public Property ModifyTime As Date
        Public Property IconPath As String
    End Class

    Private Enum SaveSortMethod
        FileName = 0
        CreateTime = 1
        ModifyTime = 2
    End Enum

    Private AllSaves As New List(Of SaveEntry)
    Private ShownSaves As New List(Of SaveEntry)
    Private SortMode As SaveSortMethod = SaveSortMethod.FileName
    Private IsLoading As Boolean = False
    Private IsSearching As Boolean = False

    Private ReadOnly Property Instance As McInstance
        Get
            Return PageInstanceLeft.Instance
        End Get
    End Property

    Private ReadOnly Property WorldPath As String
        Get
            If Instance Is Nothing Then Return ""
            Return Instance.PathIndie & "saves\"
        End Get
    End Property

    Private ReadOnly Property NoIconPath As String
        Get
            Return "pack://application:,,,/images/Icons/NoIcon.png"
        End Get
    End Property

#End Region

#Region "页面生命周期"

    Private Sub PageInstanceSaves_Loaded(sender As Object, e As RoutedEventArgs) Handles Me.Loaded
        PanEmpty.Visibility = Visibility.Collapsed
        PanListBack.Visibility = Visibility.Collapsed
        Reload()
    End Sub

    Private Sub PageInstanceSaves_PageEnter() Handles Me.PageEnter
        If IsLoaded Then Reload()
    End Sub

    Public Sub Refresh() Implements IRefreshable.Refresh
        If IsLoaded Then Reload()
    End Sub

    ''' <summary>扫描目录并重建列表。</summary>
    Friend Sub Reload()
        If IsLoading Then Return
        IsLoading = True
        PanLoad.Visibility = Visibility.Visible
        RunInThread(
        Sub()
            Dim Entries As New List(Of SaveEntry)
            Try
                Dim Path As String = WorldPath
                If Path.Length > 0 AndAlso Directory.Exists(Path) Then
                    For Each Folder As String In Directory.EnumerateDirectories(Path)
                        Try
                            Entries.Add(New SaveEntry With {
                                .FolderPath = Folder,
                                .Title = New DirectoryInfo(Folder).Name,
                                .CreateTime = SafeCreationTime(Folder),
                                .ModifyTime = SafeWriteTime(Folder),
                                .IconPath = ResolveIcon(Folder)
                            })
                        Catch ex As Exception
                            Logger.Warn(ex, "读取存档目录失败：" & Folder)
                        End Try
                    Next
                End If
            Catch ex As Exception
                Logger.Error(ex, "加载存档列表失败")
            Finally
                AllSaves = Entries
                IsLoading = False
                RunInUi(Sub() ApplyAndBuild())
            End Try
        End Sub)
    End Sub

    Private Sub ApplyAndBuild()
        PanLoad.Visibility = Visibility.Collapsed
        Dim Keyword As String = If(SearchBox.Text, "").Trim
        IsSearching = Keyword.Length > 0
        If IsSearching Then
            ShownSaves = AllSaves.Where(Function(e) e.Title.IndexOf(Keyword, StringComparison.OrdinalIgnoreCase) >= 0).ToList()
        Else
            ShownSaves = New List(Of SaveEntry)(AllSaves)
        End If
        Select Case SortMode
            Case SaveSortMethod.CreateTime
                ShownSaves.Sort(Function(a, b) b.CreateTime.CompareTo(a.CreateTime))
            Case SaveSortMethod.ModifyTime
                ShownSaves.Sort(Function(a, b) b.ModifyTime.CompareTo(a.ModifyTime))
            Case Else
                ShownSaves.Sort(Function(a, b) String.Compare(a.Title, b.Title, StringComparison.OrdinalIgnoreCase))
        End Select

        PanList.Children.Clear()
        For Each Entry As SaveEntry In ShownSaves
            PanList.Children.Add(CreateSaveItem(Entry))
        Next
        PanEmpty.Visibility = If(AllSaves.Count = 0, Visibility.Visible, Visibility.Collapsed)
        PanListBack.Visibility = If(AllSaves.Count = 0, Visibility.Collapsed, Visibility.Visible)
    End Sub

    Private Function CreateSaveItem(Entry As SaveEntry) As MyListItem
        Dim Item As New MyListItem With {
            .SnapsToDevicePixels = True,
            .Type = MyListItem.CheckType.Clickable,
            .Title = Entry.Title,
            .Info = "修改于 " & Entry.ModifyTime.ToString("yyyy-MM-dd HH:mm"),
            .Logo = Entry.IconPath,
            .LogoScale = 1.0,
            .Tag = Entry.FolderPath
        }
        AddHandler Item.Click, Sub(ss, ee) OpenDetails(Entry.FolderPath)

        Dim BtnOpen As New MyIconButton With {.LogoScale = 1.05, .Logo = Logo.IconButtonOpen, .Tag = Entry.FolderPath}
        BtnOpen.ToolTip = "打开文件夹"
        AddHandler BtnOpen.Click, Sub(ss, ee) OpenFolder(CType(ss.Tag, String))

        Dim BtnInfo As New MyIconButton With {.LogoScale = 1, .Logo = Logo.IconButtonInfo, .Tag = Entry.FolderPath}
        BtnInfo.ToolTip = "详情"
        AddHandler BtnInfo.Click, Sub(ss, ee) OpenDetails(CType(ss.Tag, String))

        Dim BtnCopy As New MyIconButton With {.LogoScale = 1, .Logo = Logo.IconButtonSave, .Tag = Entry.FolderPath}
        BtnCopy.ToolTip = "复制文件夹路径"
        AddHandler BtnCopy.Click, Sub(ss, ee) CopySave(CType(ss.Tag, String))

        Dim BtnDatapack As New MyIconButton With {.LogoScale = 1, .Logo = Logo.IconButtonEdit, .Tag = Entry.FolderPath}
        BtnDatapack.ToolTip = "管理数据包"
        AddHandler BtnDatapack.Click, Sub(ss, ee) OpenDatapacks(CType(ss.Tag, String))

        Dim BtnDelete As New MyIconButton With {.LogoScale = 1, .Logo = Logo.IconButtonDelete, .Tag = Item}
        BtnDelete.ToolTip = "删除"
        AddHandler BtnDelete.Click, AddressOf DeleteSave_Click

        Item.Buttons = {BtnOpen, BtnInfo, BtnDatapack, BtnCopy, BtnDelete}
        Return Item
    End Function

#End Region

#Region "按钮事件"

    Private Sub SearchBox_TextChanged() Handles SearchBox.TextChanged
        If IsLoaded AndAlso Not IsLoading Then ApplyAndBuild()
    End Sub

    Private Sub BtnSort_Click(sender As Object, e As MouseButtonEventArgs) Handles BtnSort.Click
        SortMode = CType((CInt(SortMode) + 1) Mod 3, SaveSortMethod)
        BtnSort.Text = "排序：" & SortName(SortMode)
        If IsLoaded AndAlso Not IsLoading Then ApplyAndBuild()
    End Sub

    Private Sub BtnOpenFolder_Click(sender As Object, e As MouseButtonEventArgs) Handles BtnOpenFolder.Click, BtnEmptyOpen.Click
        Dim Path As String = WorldPath
        If Path.Length = 0 Then Return
        Try
            If Not Directory.Exists(Path) Then Directory.CreateDirectory(Path)
            OpenExplorer(Path)
        Catch ex As Exception
            Hint("打开文件夹失败：" & ex.Message, HintType.Red)
        End Try
    End Sub

    Private Sub BtnDownload_Click(sender As Object, e As MouseButtonEventArgs) Handles BtnDownload.Click, BtnEmptyDownload.Click
        FrmMain.PageChange(FormMain.PageType.Download, FormMain.PageSubType.DownloadPack)
    End Sub

    Private Sub BtnImport_Click(sender As Object, e As MouseButtonEventArgs) Handles BtnImport.Click, BtnEmptyImport.Click
        Dim Files = Dialogs.SelectFile("选择存档压缩包", False, filter:={({"zip", "rar", "mcworld"}, "存档文件")})
        If Files Is Nothing OrElse Files.Count = 0 Then Return
        ImportArchive(Files.FirstOrDefault)
    End Sub

    Private Sub DeleteSave_Click(sender As Object, e As EventArgs)
        Dim Item = CType(sender.Tag, MyListItem)
        If Item Is Nothing Then Return
        Dim Folder As String = CType(Item.Tag, String)
        Dim Name As String = If(Item.Title, "该存档")
        Dim ToBin As Boolean = MyMsgBox($"确定要删除存档「{Name}」吗？{vbCrLf}选择「移入回收站」可恢复，选择「永久删除」不可恢复。",
                                       "删除存档", "移入回收站", "永久删除", "取消", IsWarn:=True)
        If ToBin <> 1 AndAlso ToBin <> 2 Then Return
        Try
            FileUtils.Delete(Folder, ToBin = 1)
            Hint("已删除存档：" & Name, HintType.Green)
            Reload()
        Catch ex As Exception
            Logger.Error(ex, "删除存档失败：" & Folder)
            Hint("删除失败：" & ex.Message, HintType.Red)
        End Try
    End Sub

#End Region

#Region "操作"

    Private Sub OpenFolder(Folder As String)
        If String.IsNullOrEmpty(Folder) OrElse Not Directory.Exists(Folder) Then Return
        Try
            OpenExplorer(Folder)
        Catch ex As Exception
            Logger.Warn(ex, "打开存档文件夹失败")
        End Try
    End Sub

    Private Sub OpenDetails(Folder As String)
        If String.IsNullOrEmpty(Folder) Then Return
        If Not Directory.Exists(Folder) Then
            Hint("存档文件夹不存在", HintType.Red)
            Return
        End If
        PageInstanceSavesInfo.TargetSaveFolder = Folder
        If FrmInstanceLeft Is Nothing Then FrmInstanceLeft = New PageInstanceLeft
        FrmInstanceLeft.PageChange(FormMain.PageSubType.InstanceSavesInfo)
    End Sub

    Private Sub OpenDatapacks(Folder As String)
        If String.IsNullOrEmpty(Folder) OrElse Not Directory.Exists(Folder) Then
            Hint("存档文件夹不存在", HintType.Red)
            Return
        End If
        PageInstanceDatapack.TargetSaveFolder = Folder
        FrmInstanceLeft.PageChange(FormMain.PageSubType.InstanceDatapack)
    End Sub

    Private Sub CopySave(Folder As String)
        If String.IsNullOrEmpty(Folder) OrElse Not Directory.Exists(Folder) Then
            Hint("存档文件夹不存在", HintType.Blue)
            Return
        End If
        Try
            My.Computer.Clipboard.SetText(Folder)
            Hint("已复制存档路径到剪贴板", HintType.Green)
        Catch ex As Exception
            Logger.Warn(ex, "复制存档路径失败")
            Hint("复制失败：" & ex.Message, HintType.Red)
        End Try
    End Sub

    Private Sub ImportArchive(Archive As String)
        If String.IsNullOrEmpty(Archive) OrElse Not File.Exists(Archive) Then Return
        Dim Dest As String = WorldPath
        If Dest.Length = 0 Then Return
        RunInThread(
        Sub()
            Try
                If Not Directory.Exists(Dest) Then Directory.CreateDirectory(Dest)
                Dim Temp As String = PathTemp & "SaveImport\"
                If Directory.Exists(Temp) Then Directory.Delete(Temp, True)
                FileUtils.ExtractToDirectory(Archive, Temp)
                '找到包含 level.dat 的目录作为存档根
                Dim Candidates = Directory.EnumerateDirectories(Temp, "*", SearchOption.AllDirectories).Where(Function(d) File.Exists(Path.Combine(d, "level.dat"))).ToList()
                Dim Name As String = Path.GetFileNameWithoutExtension(Archive)
                If Candidates.Count > 0 Then
                    Dim Source = Candidates(0)
                    Name = New DirectoryInfo(Source).Name
                    Dim Target = Path.Combine(Dest, Name)
                    If Directory.Exists(Target) Then Target = Path.Combine(Dest, Name & "_" & Date.Now.ToString("HHmmss"))
                    Directory.Move(Source, Target)
                ElseIf File.Exists(Path.Combine(Temp, "level.dat")) Then
                    Dim Target = Path.Combine(Dest, Name)
                    If Directory.Exists(Target) Then Target = Path.Combine(Dest, Name & "_" & Date.Now.ToString("HHmmss"))
                    Directory.Move(Temp, Target)
                Else
                    Throw New Exception("压缩包内没有找到有效存档（缺少 level.dat）")
                End If
                RunInUi(Sub() Hint("存档导入成功", HintType.Green))
                Reload()
            Catch ex As Exception
                Logger.Error(ex, "导入存档失败：" & Archive)
                RunInUi(Sub() Hint("导入失败：" & ex.Message, HintType.Red))
            End Try
        End Sub)
    End Sub

#End Region

#Region "工具"

    Private Shared Function ResolveIcon(Folder As String) As String
        Dim Icon As String = Path.Combine(Folder, "icon.png")
        If File.Exists(Icon) Then Return Icon
        Return "pack://application:,,,/images/Icons/NoIcon.png"
    End Function

    Private Shared Function SafeCreationTime(Path As String) As Date
        Try
            Return Directory.GetCreationTime(Path)
        Catch
            Return Date.MinValue
        End Try
    End Function

    Private Shared Function SafeWriteTime(Path As String) As Date
        Try
            Return File.GetLastWriteTime(Path)
        Catch
            Return Date.MinValue
        End Try
    End Function

    Private Shared Function SortName(Mode As SaveSortMethod) As String
        Select Case Mode
            Case SaveSortMethod.CreateTime
                Return "创建时间"
            Case SaveSortMethod.ModifyTime
                Return "修改时间"
            Case Else
                Return "名称"
        End Select
    End Function

#End Region

End Class
