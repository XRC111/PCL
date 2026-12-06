Imports System.IO
Imports Newtonsoft.Json.Linq

''' <summary>
''' 社区资源收藏夹：轻量实现，移植自 PCL CE 的 CompFavorites。
''' 使用原版 ResourceProject 模型，按平台 + 工程 ID 收藏，支持分组、备注、导入导出。
''' 数据持久化到 PathTemp\CompFavorites.json，与主程序其它缓存隔离。
''' </summary>
Module ModCompFavorites

    ''' <summary>一个收藏项。</summary>
    Public Class FavItem
        Public Property Id As String = ""
        ''' <summary>平台整数值（ResourcePlatforms）。</summary>
        Public Property Platform As Integer = 0
        ''' <summary>资源种类整数值（ResourceTypes）。</summary>
        Public Property Type As Integer = 0
        ''' <summary>备注。</summary>
        Public Property Note As String = ""
    End Class

    ''' <summary>一个收藏夹分组。</summary>
    Public Class FavFolder
        Public Property Name As String = "默认收藏夹"
        Public Property Items As New List(Of FavItem)
    End Class

    Private ReadOnly Property StorePath As String
        Get
            Return PathTemp & "CompFavorites.json"
        End Get
    End Property

    ''' <summary>所有收藏夹。始终至少有一个分组。</summary>
    Public Property Folders As New List(Of FavFolder)

    Private Loaded As Boolean = False

    ''' <summary>确保数据已从磁盘加载。</summary>
    Public Sub EnsureLoaded()
        If Loaded Then Return
        Loaded = True
        Try
            Folders = New List(Of FavFolder)
            If File.Exists(StorePath) Then
                Dim Arr = JArray.Parse(File.ReadAllText(StorePath))
                For Each Tok In Arr
                    Dim Folder As New FavFolder With {.Name = If(Tok("Name")?.ToString(), "收藏夹")}
                    If Tok("Items") IsNot Nothing Then
                        For Each It In CType(Tok("Items"), JArray)
                            Folder.Items.Add(New FavItem With {
                                .Id = If(It("Id")?.ToString(), ""),
                                .Platform = If(It("Platform") IsNot Nothing, It("Platform").ToObject(Of Integer), 0),
                                .Type = If(It("Type") IsNot Nothing, It("Type").ToObject(Of Integer), 0),
                                .Note = If(It("Note")?.ToString(), "")
                            })
                        Next
                    End If
                    Folders.Add(Folder)
                Next
            End If
        Catch ex As Exception
            Logger.Warn(ex, "读取资源收藏失败，将使用空收藏夹")
            Folders = New List(Of FavFolder)
        End Try
        If Folders.Count = 0 Then Folders.Add(New FavFolder With {.Name = "默认收藏夹"})
    End Sub

    ''' <summary>保存数据到磁盘。</summary>
    Public Sub Save()
        Try
            Dim Arr As New JArray
            For Each Folder In Folders
                Dim Obj As New JObject
                Obj("Name") = Folder.Name
                Dim Items As New JArray
                For Each It In Folder.Items
                    Dim Io As New JObject
                    Io("Id") = It.Id
                    Io("Platform") = It.Platform
                    Io("Type") = It.Type
                    If It.Note <> "" Then Io("Note") = It.Note
                    Items.Add(Io)
                Next
                Obj("Items") = Items
                Arr.Add(Obj)
            Next
            Dim Dir = Path.GetDirectoryName(StorePath)
            If Dir <> "" AndAlso Not Directory.Exists(Dir) Then Directory.CreateDirectory(Dir)
            File.WriteAllText(StorePath, Arr.ToString)
        Catch ex As Exception
            Logger.Warn(ex, "保存资源收藏失败")
        End Try
    End Sub

    ''' <summary>判断某个工程是否已收藏（任意分组）。</summary>
    Public Function IsFavorited(Id As String, Optional Platform As Integer = -1) As Boolean
        EnsureLoaded()
        For Each Folder In Folders
            For Each It In Folder.Items
                If It.Id = Id AndAlso (Platform = -1 OrElse It.Platform = Platform) Then Return True
            Next
        Next
        Return False
    End Function

    ''' <summary>添加一个收藏到指定分组，返回是否新增成功。</summary>
    Public Function Add(FolderIndex As Integer, Id As String, Platform As Integer, Type As Integer, Optional Note As String = "") As Boolean
        EnsureLoaded()
        If FolderIndex < 0 OrElse FolderIndex >= Folders.Count Then Return False
        Dim Folder = Folders(FolderIndex)
        If Folder.Items.Any(Function(i) i.Id = Id AndAlso i.Platform = Platform) Then Return False
        Folder.Items.Add(New FavItem With {.Id = Id, .Platform = Platform, .Type = Type, .Note = Note})
        Save()
        Return True
    End Function

    ''' <summary>从所有分组移除某个工程的收藏，返回移除数量。</summary>
    Public Function Remove(Id As String, Optional Platform As Integer = -1) As Integer
        EnsureLoaded()
        Dim Count = 0
        For Each Folder In Folders
            Dim Removed = Folder.Items.Where(Function(i) i.Id = Id AndAlso (Platform = -1 OrElse i.Platform = Platform)).ToList()
            For Each It In Removed
                Folder.Items.Remove(It)
                Count += 1
            Next
        Next
        If Count > 0 Then Save()
        Return Count
    End Function

    ''' <summary>切换收藏状态：已收藏则取消，未收藏则加入第一个分组。</summary>
    Public Function Toggle(Id As String, Platform As Integer, Type As Integer, Optional Name As String = "") As Boolean
        EnsureLoaded()
        If IsFavorited(Id, Platform) Then
            Remove(Id, Platform)
            Return False
        End If
        Add(0, Id, Platform, Type, Name)
        Return True
    End Function

    ''' <summary>设置备注。</summary>
    Public Sub SetNote(Id As String, Platform As Integer, Note As String)
        EnsureLoaded()
        For Each Folder In Folders
            For Each It In Folder.Items
                If It.Id = Id AndAlso It.Platform = Platform Then
                    It.Note = Note
                    Save()
                    Return
                End If
            Next
        Next
    End Sub

    ''' <summary>新建分组。</summary>
    Public Sub NewFolder(Name As String)
        EnsureLoaded()
        Folders.Add(New FavFolder With {.Name = Name})
        Save()
    End Sub

    ''' <summary>重命名分组。</summary>
    Public Sub RenameFolder(Index As Integer, Name As String)
        EnsureLoaded()
        If Index < 0 OrElse Index >= Folders.Count Then Return
        Folders(Index).Name = Name
        Save()
    End Sub

    ''' <summary>删除分组（其中的收藏一并删除）。</summary>
    Public Sub DeleteFolder(Index As Integer)
        EnsureLoaded()
        If Index < 0 OrElse Index >= Folders.Count Then Return
        Folders.RemoveAt(Index)
        If Folders.Count = 0 Then Folders.Add(New FavFolder With {.Name = "默认收藏夹"})
        Save()
    End Sub

    ''' <summary>导出当前分组为 JSON 字符串（用于分享）。</summary>
    Public Function ExportFolder(Index As Integer) As String
        EnsureLoaded()
        If Index < 0 OrElse Index >= Folders.Count Then Return ""
        Dim Obj As New JObject
        Obj("Name") = Folders(Index).Name
        Dim Items As New JArray
        For Each It In Folders(Index).Items
            Dim Io As New JObject
            Io("Id") = It.Id
            Io("Platform") = It.Platform
            Io("Type") = It.Type
            Io("Note") = It.Note
            Items.Add(Io)
        Next
        Obj("Items") = Items
        Return Obj.ToString
    End Function

    ''' <summary>从 JSON 字符串导入一个分组。</summary>
    Public Function ImportFolder(Json As String) As Boolean
        EnsureLoaded()
        Try
            Dim Obj = JObject.Parse(Json)
            Dim Folder As New FavFolder With {.Name = If(Obj("Name")?.ToString(), "导入的收藏夹")}
            If Obj("Items") IsNot Nothing Then
                For Each It In CType(Obj("Items"), JArray)
                    Folder.Items.Add(New FavItem With {
                        .Id = If(It("Id")?.ToString(), ""),
                        .Platform = If(It("Platform") IsNot Nothing, It("Platform").ToObject(Of Integer), 0),
                        .Type = If(It("Type") IsNot Nothing, It("Type").ToObject(Of Integer), 0),
                        .Note = If(It("Note")?.ToString(), "")
                    })
                Next
            End If
            Folders.Add(Folder)
            Save()
            Return True
        Catch ex As Exception
            Logger.Warn(ex, "导入收藏夹失败")
            Return False
        End Try
    End Function

End Module
