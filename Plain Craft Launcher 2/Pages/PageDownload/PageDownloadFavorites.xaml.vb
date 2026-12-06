''' <summary>
''' 资源收藏页：按收藏夹分组展示已收藏的社区资源，支持搜索、打开详情、编辑备注、取消收藏、
''' 以及收藏夹的新建/重命名/删除/导入/导出。移植自 PCL CE 的 PageDownloadCompFavorites，
''' 按原版 VB/WPF 框架重写，复用原版 ResourceProject 模型。
''' </summary>
Public Class PageDownloadFavorites
    Implements IRefreshable

#Region "字段与状态"

    Private SelectedFolder As Integer = 0
    Private IsLoading As Boolean = False

#End Region

#Region "页面生命周期"

    Private Sub PageDownloadFavorites_Loaded(sender As Object, e As RoutedEventArgs) Handles Me.Loaded
        ModCompFavorites.EnsureLoaded()
        If SelectedFolder >= ModCompFavorites.Folders.Count Then SelectedFolder = 0
        RefreshFolders()
        Reload()
    End Sub

    Private Sub PageDownloadFavorites_PageEnter() Handles Me.PageEnter
        If IsLoaded Then
            ModCompFavorites.EnsureLoaded()
            RefreshFolders()
            Reload()
        End If
    End Sub

    Public Sub Refresh() Implements IRefreshable.Refresh
        If IsLoaded Then
            ModCompFavorites.EnsureLoaded()
            RefreshFolders()
            Reload()
        End If
    End Sub

#End Region

#Region "收藏夹下拉"

    Private Sub RefreshFolders()
        ComboFolder.Items.Clear()
        For i = 0 To ModCompFavorites.Folders.Count - 1
            ComboFolder.Items.Add(New MyComboBoxItem With {
                .Content = ModCompFavorites.Folders(i).Name,
                .Tag = i
            })
        Next
        If ComboFolder.Items.Count > 0 Then
            SelectedFolder = Math.Max(0, Math.Min(SelectedFolder, ComboFolder.Items.Count - 1))
            ComboFolder.SelectedIndex = SelectedFolder
        End If
    End Sub

    Private Sub ComboFolder_SelectionChanged(sender As Object, e As SelectionChangedEventArgs) Handles ComboFolder.SelectionChanged
        If IsLoaded AndAlso ComboFolder.SelectedIndex >= 0 AndAlso ComboFolder.SelectedIndex <> SelectedFolder Then
            SelectedFolder = ComboFolder.SelectedIndex
            Reload()
        End If
    End Sub

#End Region

#Region "列表加载"

    ''' <summary>按当前收藏夹与搜索词，联网获取资源信息并重建列表。</summary>
    Friend Sub Reload()
        If IsLoading OrElse Not IsLoaded Then Return
        IsLoading = True
        PanLoad.Visibility = Visibility.Visible
        PanEmpty.Visibility = Visibility.Collapsed
        PanListBack.Visibility = Visibility.Collapsed
        RunInThread(
        Sub()
            Dim Results As New List(Of ResourceProject)
            Dim FailedIds As New List(Of String)
            Try
                ModCompFavorites.EnsureLoaded()
                Dim Folder As ModCompFavorites.FavFolder = Nothing
                If SelectedFolder >= 0 AndAlso SelectedFolder < ModCompFavorites.Folders.Count Then Folder = ModCompFavorites.Folders(SelectedFolder)
                If Folder IsNot Nothing Then
                    Dim Keyword As String = If(SearchBox.Text, "").Trim
                    '按平台分组，因为 FromProjectIds 要求单一平台
                    Dim Groups = Folder.Items.Where(Function(i) i.Id <> "").GroupBy(Function(i) i.Platform)
                    For Each Group In Groups
                        Try
                            Dim Platform = CType(Group.Key, ResourcePlatforms)
                            If Not Platform.Flags.IsSingle Then
                                '平台值非法时逐个尝试
                                For Each It In Group
                                    Try
                                        Results.Add(ResourceProject.FromProjectId(It.Id, CType(1, ResourcePlatforms)))
                                    Catch
                                        FailedIds.Add(It.Id)
                                    End Try
                                Next
                                Continue For
                            End If
                            For Each Proj In ResourceProject.FromProjectIds(Group.Select(Function(i) i.Id), Platform)
                                Results.Add(Proj)
                            Next
                        Catch ex As Exception
                            Logger.Warn(ex, "获取一组收藏资源失败")
                            For Each It In Group
                                FailedIds.Add(It.Id)
                            Next
                        End Try
                    Next
                    '搜索过滤
                    If Keyword <> "" Then
                        Results = Results.Where(Function(p) p.RawName.IndexOf(Keyword, StringComparison.OrdinalIgnoreCase) >= 0 OrElse
                                                          p.TranslatedName.IndexOf(Keyword, StringComparison.OrdinalIgnoreCase) >= 0 OrElse
                                                          p.Slug.IndexOf(Keyword, StringComparison.OrdinalIgnoreCase) >= 0).ToList()
                    End If
                End If
            Catch ex As Exception
                Logger.Error(ex, "加载收藏资源失败")
            Finally
                IsLoading = False
                RunInUi(Sub() ApplyAndBuild(Results, FailedIds))
            End Try
        End Sub)
    End Sub

    Private Sub ApplyAndBuild(Results As List(Of ResourceProject), FailedIds As List(Of String))
        PanLoad.Visibility = Visibility.Collapsed
        PanList.Children.Clear()
        For Each Proj In Results
            PanList.Children.Add(CreateItem(Proj))
        Next
        Dim FolderEmpty As Boolean = (SelectedFolder < 0 OrElse SelectedFolder >= ModCompFavorites.Folders.Count OrElse
                                       ModCompFavorites.Folders(SelectedFolder).Items.Count = 0)
        PanEmpty.Visibility = If(FolderEmpty AndAlso If(SearchBox.Text, "").Trim = "", Visibility.Visible, Visibility.Collapsed)
        PanListBack.Visibility = If(Results.Count = 0 AndAlso PanEmpty.Visibility = Visibility.Visible, Visibility.Collapsed, Visibility.Visible)
    End Sub

    Private Function CreateItem(Proj As ResourceProject) As MyListItem
        Dim Note As String = ""
        ModCompFavorites.EnsureLoaded()
        If SelectedFolder >= 0 AndAlso SelectedFolder < ModCompFavorites.Folders.Count Then
            Dim Found = ModCompFavorites.Folders(SelectedFolder).Items.FirstOrDefault(Function(i) i.Id = Proj.Id AndAlso i.Platform = CInt(Proj.Platform))
            If Found IsNot Nothing Then Note = Found.Note
        End If

        Dim Titles = Proj.GetControlTitle(True)
        Dim Item As New MyListItem With {
            .SnapsToDevicePixels = True,
            .Type = MyListItem.CheckType.Clickable,
            .Title = Titles.Title,
            .Info = If(Note <> "", "备注：" & Note & "    ", "") & "来源：" & Proj.Platform.ToString,
            .Tag = Proj
        }
        'Logo
        If String.IsNullOrEmpty(Proj.LogoUrl) Then
            Item.Logo = PathImage & "Icons/NoIcon.png"
        Else
            Item.Logo = Proj.LogoUrl
        End If
        '点击打开详情（MyResourceItem 的详情打开逻辑这里手动实现）
        AddHandler Item.Click, Sub(ss, ee) OpenDetail(Proj)

        Dim BtnOpen As New MyIconButton With {.LogoScale = 1.05, .Logo = Logo.IconButtonOpen}
        BtnOpen.ToolTip = "查看详情"
        AddHandler BtnOpen.Click, Sub(ss, ee) OpenDetail(Proj)

        Dim BtnNote As New MyIconButton With {.LogoScale = 1, .Logo = Logo.IconButtonInfo}
        BtnNote.ToolTip = "编辑备注"
        AddHandler BtnNote.Click, Sub(ss, ee) EditNote(Proj)

        Dim BtnRemove As New MyIconButton With {.LogoScale = 1, .Logo = Logo.IconButtonDelete}
        BtnRemove.ToolTip = "取消收藏"
        AddHandler BtnRemove.Click, Sub(ss, ee) RemoveFavorite(Proj)

        Item.Buttons = {BtnOpen, BtnNote, BtnRemove}
        Return Item
    End Function

#End Region

#Region "操作"

    Private Sub OpenDetail(Proj As ResourceProject)
        Try
            Dim TargetType As ResourceTypes = Proj.Types
            FrmMain.PageChange(New FormMain.PageStackData With {.Page = FormMain.PageType.ResourceDetail,
                                                               .Additional = {Proj, Proj.TranslatedName,
                                                                              Nothing, ModLoaders.None, TargetType}})
        Catch ex As Exception
            Logger.Warn(ex, "打开收藏资源详情失败")
        End Try
    End Sub

    Private Sub EditNote(Proj As ResourceProject)
        ModCompFavorites.EnsureLoaded()
        If SelectedFolder < 0 OrElse SelectedFolder >= ModCompFavorites.Folders.Count Then Return
        Dim OldNote As String = ""
        Dim Found = ModCompFavorites.Folders(SelectedFolder).Items.FirstOrDefault(Function(i) i.Id = Proj.Id AndAlso i.Platform = CInt(Proj.Platform))
        If Found IsNot Nothing Then OldNote = Found.Note
        Dim NewNote = MyMsgBoxInput("编辑备注", "为「" & Proj.TranslatedName & "」添加备注（可留空）：", OldNote)
        If NewNote Is Nothing Then Return
        ModCompFavorites.SetNote(Proj.Id, CInt(Proj.Platform), NewNote.Trim)
        Reload()
    End Sub

    Private Sub RemoveFavorite(Proj As ResourceProject)
        If MyMsgBox("确定要取消收藏「" & Proj.TranslatedName & "」吗？", "取消收藏", "确定", "取消") = 2 Then Return
        ModCompFavorites.Remove(Proj.Id, CInt(Proj.Platform))
        Hint("已取消收藏", Log:=False)
        Reload()
    End Sub

#End Region

#Region "收藏夹管理按钮"

    Private Sub BtnNewFolder_Click(sender As Object, e As MouseButtonEventArgs) Handles BtnNewFolder.Click
        Dim Name = MyMsgBoxInput("新建收藏夹", "输入收藏夹名称：", "收藏夹 " & (ModCompFavorites.Folders.Count + 1))
        If Name Is Nothing OrElse Name.Trim = "" Then Return
        ModCompFavorites.NewFolder(Name.Trim)
        SelectedFolder = ModCompFavorites.Folders.Count - 1
        RefreshFolders()
        Reload()
    End Sub

    Private Sub BtnRenameFolder_Click(sender As Object, e As MouseButtonEventArgs) Handles BtnRenameFolder.Click
        If SelectedFolder < 0 OrElse SelectedFolder >= ModCompFavorites.Folders.Count Then Return
        Dim OldName = ModCompFavorites.Folders(SelectedFolder).Name
        Dim Name = MyMsgBoxInput("重命名收藏夹", "输入新的收藏夹名称：", OldName)
        If Name Is Nothing OrElse Name.Trim = "" Then Return
        ModCompFavorites.RenameFolder(SelectedFolder, Name.Trim)
        RefreshFolders()
    End Sub

    Private Sub BtnDeleteFolder_Click(sender As Object, e As MouseButtonEventArgs) Handles BtnDeleteFolder.Click
        If SelectedFolder < 0 OrElse SelectedFolder >= ModCompFavorites.Folders.Count Then Return
        If ModCompFavorites.Folders.Count <= 1 Then
            Hint("至少需要保留一个收藏夹", HintType.Red)
            Return
        End If
        Dim Name = ModCompFavorites.Folders(SelectedFolder).Name
        If MyMsgBox("确定要删除收藏夹「" & Name & "」及其中的所有收藏吗？此操作不可撤销。", "删除收藏夹", "确定", "取消") = 2 Then Return
        ModCompFavorites.DeleteFolder(SelectedFolder)
        SelectedFolder = 0
        RefreshFolders()
        Reload()
    End Sub

    Private Sub BtnImport_Click(sender As Object, e As MouseButtonEventArgs) Handles BtnImport.Click
        Dim Json = MyMsgBoxInput("导入收藏夹", "粘贴导出的收藏夹 JSON：", "")
        If Json Is Nothing OrElse Json.Trim = "" Then Return
        If ModCompFavorites.ImportFolder(Json.Trim) Then
            Hint("导入成功", Log:=False)
            SelectedFolder = ModCompFavorites.Folders.Count - 1
            RefreshFolders()
            Reload()
        Else
            Hint("导入失败：JSON 格式不正确", HintType.Red)
        End If
    End Sub

    Private Sub BtnExport_Click(sender As Object, e As MouseButtonEventArgs) Handles BtnExport.Click
        If SelectedFolder < 0 OrElse SelectedFolder >= ModCompFavorites.Folders.Count Then Return
        Dim Json = ModCompFavorites.ExportFolder(SelectedFolder)
        Try
            Clipboard.SetText(Json)
            Hint("已复制收藏夹 JSON 到剪贴板", Log:=False)
        Catch ex As Exception
            Logger.Warn(ex, "复制收藏夹 JSON 失败")
        End Try
    End Sub

    Private Sub BtnRefresh_Click(sender As Object, e As MouseButtonEventArgs) Handles BtnRefresh.Click
        ResourceProject.Cache.Clear()
        Reload()
    End Sub

    Private Sub SearchBox_TextChanged() Handles SearchBox.TextChanged
        If IsLoaded AndAlso Not IsLoading Then Reload()
    End Sub

#End Region

End Class
