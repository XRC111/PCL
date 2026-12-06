Imports System.IO

''' <summary>
''' 实例截图管理：以图片墙展示 screenshots 目录的截图，支持打开、复制路径、删除到回收站。
''' 移植自 PCL CE 的 PageInstanceScreenshot，按原版 VB/WPF 框架重写。
''' </summary>
Public Class PageInstanceScreenshot
    Implements IRefreshable

    Private IsLoading As Boolean = False
    Private ScreenshotFiles As New List(Of String)

    Private ReadOnly Property Instance As McInstance
        Get
            Return PageInstanceLeft.Instance
        End Get
    End Property

    Private ReadOnly Property ShotPath As String
        Get
            If Instance Is Nothing Then Return ""
            Return Instance.PathIndie & "screenshots\"
        End Get
    End Property

    Private Sub PageInstanceScreenshot_Loaded(sender As Object, e As RoutedEventArgs) Handles Me.Loaded
        PanEmpty.Visibility = Visibility.Collapsed
        PanListBack.Visibility = Visibility.Collapsed
        Reload()
    End Sub

    Private Sub PageInstanceScreenshot_PageEnter() Handles Me.PageEnter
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
            Dim Files As New List(Of String)
            Try
                Dim Path As String = ShotPath
                If Path.Length > 0 AndAlso Directory.Exists(Path) Then
                    Dim Exts = {".png", ".jpg", ".jpeg", ".webp", ".bmp"}
                    Files = Directory.EnumerateFiles(Path).Where(Function(f) Exts.Contains(New FileInfo(f).Extension.ToLowerInvariant())).OrderByDescending(Function(f) File.GetLastWriteTime(f)).ToList()
                End If
            Catch ex As Exception
                Logger.Error(ex, "加载截图列表失败")
            Finally
                ScreenshotFiles = Files
                IsLoading = False
                RunInUi(Sub() BuildList())
            End Try
        End Sub)
    End Sub

    Private Sub BuildList()
        PanLoad.Visibility = Visibility.Collapsed
        PanScreenshots.Children.Clear()
        For Each File As String In ScreenshotFiles
            PanScreenshots.Children.Add(CreateShotCard(File))
        Next
        PanEmpty.Visibility = If(ScreenshotFiles.Count = 0, Visibility.Visible, Visibility.Collapsed)
        PanListBack.Visibility = If(ScreenshotFiles.Count = 0, Visibility.Collapsed, Visibility.Visible)
    End Sub

    Private Function CreateShotCard(File As String) As MyCard
        Dim Card As New MyCard With {
            .Width = 210.0,
            .Height = 175.0,
            .Margin = New Thickness(7),
            .Tag = File,
            .SnapsToDevicePixels = True,
            .Cursor = Cursors.Hand
        }
        Card.ToolTip = Path.GetFileName(File)
        Dim Grid As New Grid
        Grid.RowDefinitions.Add(New RowDefinition With {.Height = New GridLength(125)})
        Grid.RowDefinitions.Add(New RowDefinition With {.Height = GridLength.Auto})

        Dim Img As New MyImage With {
            .Source = File,
            .Stretch = Stretch.Uniform,
            .Margin = New Thickness(4, 4, 4, 0),
            .IsHitTestVisible = False
        }
        Grid.Children.Add(Img)
        Grid.SetRow(Img, 0)

        Dim BtnBar As New StackPanel With {
            .Orientation = Orientation.Horizontal,
            .HorizontalAlignment = HorizontalAlignment.Center,
            .Margin = New Thickness(3, 4, 3, 3)
        }
        Dim BtnOpen As New MyIconButton With {.LogoScale = 1, .Logo = Logo.IconButtonOpen, .Tag = File}
        BtnOpen.ToolTip = "打开"
        AddHandler BtnOpen.Click, Sub(ss, ee) OpenShot(CType(ss.Tag, String))
        BtnBar.Children.Add(BtnOpen)

        Dim BtnCopy As New MyIconButton With {.LogoScale = 1, .Logo = Logo.IconButtonSave, .Tag = File}
        BtnCopy.ToolTip = "复制文件路径"
        AddHandler BtnCopy.Click, Sub(ss, ee) CopyPath(CType(ss.Tag, String))
        BtnBar.Children.Add(BtnCopy)

        Dim BtnDelete As New MyIconButton With {.LogoScale = 1, .Logo = Logo.IconButtonDelete, .Tag = Card}
        BtnDelete.ToolTip = "删除"
        AddHandler BtnDelete.Click, AddressOf DeleteShot_Click
        BtnBar.Children.Add(BtnDelete)

        Grid.Children.Add(BtnBar)
        Grid.SetRow(BtnBar, 1)
        Card.Children.Add(Grid)
        AddHandler Card.MouseLeftButtonUp, Sub(ss, ee) OpenShot(CType(Card.Tag, String))
        Return Card
    End Function

    Private Sub DeleteShot_Click(sender As Object, e As EventArgs)
        Dim Card = CType(sender.Tag, MyCard)
        If Card Is Nothing Then Return
        Dim File As String = CType(Card.Tag, String)
        Dim Name As String = Path.GetFileName(File)
        Dim ToBin As Boolean = MyMsgBox($"确定要删除截图「{Name}」吗？{vbCrLf}选择「移入回收站」可恢复。",
                                       "删除截图", "移入回收站", "永久删除", "取消", IsWarn:=True)
        If ToBin <> 1 AndAlso ToBin <> 2 Then Return
        Try
            FileUtils.Delete(File, ToBin = 1)
            ScreenshotFiles.Remove(File)
            PanScreenshots.Children.Remove(Card)
            Hint("已删除截图：" & Name, HintType.Green)
        Catch ex As Exception
            Logger.Error(ex, "删除截图失败：" & File)
            Hint("删除失败：" & ex.Message, HintType.Red)
        End Try
    End Sub

    Private Sub OpenShot(File As String)
        If String.IsNullOrEmpty(File) OrElse Not System.IO.File.Exists(File) Then Return
        Try
            Process.Start(New ProcessStartInfo(File) With {.UseShellExecute = True})
        Catch ex As Exception
            Logger.Warn(ex, "打开截图失败")
            Hint("打开失败：" & ex.Message, HintType.Red)
        End Try
    End Sub

    Private Sub CopyPath(File As String)
        If String.IsNullOrEmpty(File) Then Return
        Try
            My.Computer.Clipboard.SetText(File)
            Hint("已复制截图路径到剪贴板", HintType.Green)
        Catch ex As Exception
            Logger.Warn(ex, "复制路径失败")
        End Try
    End Sub

    Private Sub BtnOpenFolder_Click(sender As Object, e As MouseButtonEventArgs) Handles BtnOpenFolder.Click, BtnEmptyOpen.Click
        Dim Path As String = ShotPath
        If Path.Length = 0 Then Return
        Try
            If Not Directory.Exists(Path) Then Directory.CreateDirectory(Path)
            OpenExplorer(Path)
        Catch ex As Exception
            Hint("打开文件夹失败：" & ex.Message, HintType.Red)
        End Try
    End Sub

    Private Sub BtnRefresh_Click(sender As Object, e As MouseButtonEventArgs) Handles BtnRefresh.Click
        Reload()
    End Sub

End Class
