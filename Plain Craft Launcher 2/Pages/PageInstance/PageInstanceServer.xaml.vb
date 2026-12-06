Imports System.IO

''' <summary>
''' 实例服务器管理：读写 servers.dat（NBT），展示/搜索服务器列表，支持添加、编辑、删除。
''' 移植自 PCL CE 的 PageInstanceServer，按原版 VB/WPF 框架重写（基础管理，不含 Ping/图标回写）。
''' </summary>
Public Class PageInstanceServer
    Implements IRefreshable

    Private Servers As New List(Of ModNbt.ServerInfo)
    Private IsLoading As Boolean = False

    Private ReadOnly Property Instance As McInstance
        Get
            Return PageInstanceLeft.Instance
        End Get
    End Property

    Private ReadOnly Property ServersPath As String
        Get
            If Instance Is Nothing Then Return ""
            Return Instance.PathIndie & "servers.dat"
        End Get
    End Property

    Private Sub PageInstanceServer_Loaded(sender As Object, e As RoutedEventArgs) Handles Me.Loaded
        PanEmpty.Visibility = Visibility.Collapsed
        PanListBack.Visibility = Visibility.Collapsed
        Reload()
    End Sub

    Private Sub PageInstanceServer_PageEnter() Handles Me.PageEnter
        If IsLoaded Then Reload()
    End Sub

    Public Sub Refresh() Implements IRefreshable.Refresh
        If IsLoaded Then Reload()
    End Sub

    Friend Sub Reload()
        If IsLoading Then Return
        IsLoading = True
        PanLoad.Visibility = Visibility.Visible
        RunInThread(
        Sub()
            Dim Loaded As New List(Of ModNbt.ServerInfo)
            Try
                Dim Path As String = ServersPath
                If Path.Length > 0 Then Loaded = ModNbt.ReadServers(Path)
            Catch ex As Exception
                Logger.Error(ex, "读取服务器列表失败")
            Finally
                Servers = Loaded
                IsLoading = False
                RunInUi(Sub() BuildList())
            End Try
        End Sub)
    End Sub

    Private Sub BuildList()
        PanLoad.Visibility = Visibility.Collapsed
        Dim Keyword As String = If(SearchBox.Text, "").Trim
        Dim Shown = If(Keyword.Length > 0,
                       Servers.Where(Function(s) (s.Name & " " & s.Ip).IndexOf(Keyword, StringComparison.OrdinalIgnoreCase) >= 0).ToList(),
                       New List(Of ModNbt.ServerInfo)(Servers))

        PanList.Children.Clear()
        For Each Srv As ModNbt.ServerInfo In Shown
            PanList.Children.Add(CreateServerItem(Srv))
        Next
        PanEmpty.Visibility = If(Servers.Count = 0, Visibility.Visible, Visibility.Collapsed)
        PanListBack.Visibility = If(Servers.Count = 0, Visibility.Collapsed, Visibility.Visible)
    End Sub

    Private Function CreateServerItem(Srv As ModNbt.ServerInfo) As MyListItem
        Dim DisplayName As String = If(String.IsNullOrWhiteSpace(Srv.Name), Srv.Ip, Srv.Name)
        Dim Item As New MyListItem With {
            .SnapsToDevicePixels = True,
            .Type = MyListItem.CheckType.Clickable,
            .Title = DisplayName,
            .Info = Srv.Ip,
            .Logo = Logo.IconButtonServer,
            .LogoScale = 0.9,
            .Tag = Srv
        }
        AddHandler Item.Click, Sub(ss, ee) EditServer(CType(Item.Tag, ModNbt.ServerInfo))

        Dim BtnEdit As New MyIconButton With {.LogoScale = 1, .Logo = Logo.IconButtonEdit, .Tag = Srv}
        BtnEdit.ToolTip = "编辑"
        AddHandler BtnEdit.Click, Sub(ss, ee) EditServer(CType(ss.Tag, ModNbt.ServerInfo))

        Dim BtnCopy As New MyIconButton With {.LogoScale = 1, .Logo = Logo.IconButtonSave, .Tag = Srv.Ip}
        BtnCopy.ToolTip = "复制地址"
        AddHandler BtnCopy.Click, Sub(ss, ee) CopyAddress(CType(ss.Tag, String))

        Dim BtnDelete As New MyIconButton With {.LogoScale = 1, .Logo = Logo.IconButtonDelete, .Tag = Srv}
        BtnDelete.ToolTip = "删除"
        AddHandler BtnDelete.Click, AddressOf DeleteServer_Click

        Item.Buttons = {BtnEdit, BtnCopy, BtnDelete}
        Return Item
    End Function

    Private Sub SearchBox_TextChanged() Handles SearchBox.TextChanged
        If IsLoaded AndAlso Not IsLoading Then BuildList()
    End Sub

    Private Sub BtnAdd_Click(sender As Object, e As MouseButtonEventArgs) Handles BtnAdd.Click, BtnEmptyAdd.Click
        Dim Result = AddServerDialog(Nothing)
        If Result Is Nothing Then Return
        Servers.Add(Result)
        SaveServers()
        BuildList()
        Hint("已添加服务器", HintType.Green)
    End Sub

    Private Sub BtnRefresh_Click(sender As Object, e As MouseButtonEventArgs) Handles BtnRefresh.Click
        Reload()
    End Sub

    Private Sub BtnOpenFile_Click(sender As Object, e As MouseButtonEventArgs) Handles BtnOpenFile.Click
        Dim Path As String = ServersPath
        If Path.Length = 0 OrElse Not File.Exists(Path) Then
            Hint("servers.dat 不存在，请先进入游戏添加一个服务器", HintType.Blue)
            Return
        End If
        Try
            Process.Start(New ProcessStartInfo("explorer.exe", $"/select,""{Path}""") With {.UseShellExecute = True})
        Catch ex As Exception
            Logger.Warn(ex, "打开 servers.dat 失败")
        End Try
    End Sub

    Private Sub EditServer(Srv As ModNbt.ServerInfo)
        If Srv Is Nothing Then Return
        Dim Result = AddServerDialog(Srv)
        If Result Is Nothing Then Return
        Srv.Name = Result.Name
        Srv.Ip = Result.Ip
        SaveServers()
        BuildList()
        Hint("已保存修改", HintType.Green)
    End Sub

    Private Function AddServerDialog(Existing As ModNbt.ServerInfo) As ModNbt.ServerInfo
        Dim DefaultName As String = If(Existing IsNot Nothing, Existing.Name, "")
        Dim DefaultIp As String = If(Existing IsNot Nothing, Existing.Ip, "")
        Dim Name As String = MyMsgBoxInput("服务器名称", "请输入服务器名称（可留空）", DefaultName)
        If Name Is Nothing Then Return Nothing
        Dim Ip As String = MyMsgBoxInput("服务器地址", "请输入服务器地址（如 mc.example.com:25565）", DefaultIp)
        If Ip Is Nothing OrElse String.IsNullOrWhiteSpace(Ip) Then
            Hint("服务器地址不能为空", HintType.Red)
            Return Nothing
        End If
        Return New ModNbt.ServerInfo With {.Name = Name, .Ip = Ip.Trim, .Icon = If(Existing IsNot Nothing, Existing.Icon, "")}
    End Function

    Private Sub DeleteServer_Click(sender As Object, e As EventArgs)
        Dim Srv = CType(sender.Tag, ModNbt.ServerInfo)
        If Srv Is Nothing Then Return
        Dim DisplayName As String = If(String.IsNullOrWhiteSpace(Srv.Name), Srv.Ip, Srv.Name)
        If MyMsgBox($"确定要删除服务器「{DisplayName}」吗？", "删除服务器", "删除", "取消", IsWarn:=True) <> 1 Then Return
        Servers.Remove(Srv)
        SaveServers()
        BuildList()
        Hint("已删除服务器", HintType.Green)
    End Sub

    Private Sub CopyAddress(Address As String)
        If String.IsNullOrEmpty(Address) Then Return
        Try
            My.Computer.Clipboard.SetText(Address)
            Hint("已复制服务器地址", HintType.Green)
        Catch ex As Exception
            Logger.Warn(ex, "复制服务器地址失败")
        End Try
    End Sub

    Private Sub SaveServers()
        Dim Path As String = ServersPath
        If Path.Length = 0 Then Return
        Try
            ModNbt.WriteServers(Path, Servers)
        Catch ex As Exception
            Logger.Error(ex, "保存服务器列表失败：" & Path)
            Hint("保存失败：" & ex.Message, HintType.Red)
        End Try
    End Sub

End Class
