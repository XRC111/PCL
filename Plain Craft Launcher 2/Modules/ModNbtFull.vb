Imports System.IO
Imports System.IO.Compression
Imports System.Text

''' <summary>
''' 通用 NBT 读写（完整类型），用于存档 level.dat。
''' 与 ModNbt.vb（servers.dat 专用）独立，避免影响已上线功能。
''' </summary>
Module ModNbtFull

#Region "类型与标签"

    Public Enum NbtType As Byte
        [End] = 0
        [Byte] = 1
        [Short] = 2
        [Integer] = 3
        [Long] = 4
        [Single] = 5
        [Double] = 6
        ByteArray = 7
        [String] = 8
        List = 9
        Compound = 10
        IntArray = 11
        LongArray = 12
    End Enum

    ''' <summary>通用 NBT 标签。用各类型字段存值，List/Compound 用 Children，按 Type 区分。</summary>
    Public Class NbtTag
        Public Property Name As String = ""
        Public Property Type As NbtType = NbtType.End
        Public Property ItemType As NbtType = NbtType.End 'List 元素类型

        '标量值
        Public Property ByteValue As Byte
        Public Property ShortValue As Short
        Public Property IntValue As Integer
        Public Property LongValue As Long
        Public Property FloatValue As Single
        Public Property DoubleValue As Double
        Public Property StringValue As String = ""
        Public Property ByteArrayValue As Byte() = {}
        Public Property IntArrayValue As Integer() = {}
        Public Property LongArrayValue As Long() = {}

        'List/Compound 子项（Compound 用 Name 索引，List 忽略 Name）
        Public Property Children As New List(Of NbtTag)

        Public Function GetChild(Key As String) As NbtTag
            Return Children.FirstOrDefault(Function(t) t.Name = Key)
        End Function

        Public Function GetString(Key As String, Optional DefaultValue As String = "") As String
            Dim T = GetChild(Key)
            If T Is Nothing Then Return DefaultValue
            Return T.StringValue
        End Function

        Public Function GetInteger(Key As String, Optional DefaultValue As Integer = 0) As Integer
            Dim T = GetChild(Key)
            If T Is Nothing Then Return DefaultValue
            Return T.IntValue
        End Function

        Public Function GetLong(Key As String, Optional DefaultValue As Long = 0) As Long
            Dim T = GetChild(Key)
            If T Is Nothing Then Return DefaultValue
            Return T.LongValue
        End Function

        Public Function GetByte(Key As String, Optional DefaultValue As Byte = 0) As Byte
            Dim T = GetChild(Key)
            If T Is Nothing Then Return DefaultValue
            Return T.ByteValue
        End Function

        Public Sub SetOrAddString(Key As String, Value As String)
            Dim T = GetChild(Key)
            If T Is Nothing Then
                T = New NbtTag With {.Name = Key, .Type = NbtType.String}
                Children.Add(T)
            End If
            T.Type = NbtType.String
            T.StringValue = Value
        End Sub

        Public Sub SetOrAddByte(Key As String, Value As Byte)
            Dim T = GetChild(Key)
            If T Is Nothing Then
                T = New NbtTag With {.Name = Key, .Type = NbtType.Byte}
                Children.Add(T)
            End If
            T.Type = NbtType.Byte
            T.ByteValue = Value
        End Sub
    End Class

#End Region

#Region "读取器"

    Private Class NbtFullReader
        Private ReadOnly _s As Stream

        Public Sub New(Stream As Stream)
            _s = Stream
        End Sub

        Private Function RByte() As Byte
            Dim B(0) As Byte
            If _s.Read(B, 0, 1) <> 1 Then Throw New EndOfStreamException()
            Return B(0)
        End Function

        Private Function RShort() As Short
            Dim B(1) As Byte
            ReadFull(B)
            If BitConverter.IsLittleEndian Then Array.Reverse(B)
            Return BitConverter.ToInt16(B, 0)
        End Function

        Private Function RInt() As Integer
            Dim B(3) As Byte
            ReadFull(B)
            If BitConverter.IsLittleEndian Then Array.Reverse(B)
            Return BitConverter.ToInt32(B, 0)
        End Function

        Private Function RLong() As Long
            Dim B(7) As Byte
            ReadFull(B)
            If BitConverter.IsLittleEndian Then Array.Reverse(B)
            Return BitConverter.ToInt64(B, 0)
        End Function

        Private Function RSingle() As Single
            Dim B(3) As Byte
            ReadFull(B)
            If BitConverter.IsLittleEndian Then Array.Reverse(B)
            Return BitConverter.ToSingle(B, 0)
        End Function

        Private Function RDouble() As Double
            Dim B(7) As Byte
            ReadFull(B)
            If BitConverter.IsLittleEndian Then Array.Reverse(B)
            Return BitConverter.ToDouble(B, 0)
        End Function

        Private Sub ReadFull(B As Byte())
            Dim Off As Integer = 0
            While Off < B.Length
                Dim N = _s.Read(B, Off, B.Length - Off)
                If N = 0 Then Throw New EndOfStreamException()
                Off += N
            End While
        End Sub

        Private Function RString() As String
            Dim Len As Integer = RShort()
            If Len < 0 Then Throw New IOException("NBT 字符串长度非法")
            If Len = 0 Then Return ""
            Dim B(Len - 1) As Byte
            ReadFull(B)
            Return Encoding.UTF8.GetString(B)
        End Function

        ''' <summary>读一个带名字的 tag（根 tag 与 compound 子项）。</summary>
        Public Function ReadTag() As NbtTag
            Dim T As NbtType = CType(RByte(), NbtType)
            If T = NbtType.End Then Return Nothing
            Dim Name As String = RString()
            Return ReadPayload(T, Name)
        End Function

        ''' <summary>读 payload（List 元素无名字，故 Name 传空）。</summary>
        Private Function ReadPayload(T As NbtType, TagName As String) As NbtTag
            Dim Tag As New NbtTag With {.Name = TagName, .Type = T}
            Select Case T
                Case NbtType.Byte
                    Tag.ByteValue = RByte()
                Case NbtType.Short
                    Tag.ShortValue = RShort()
                Case NbtType.Integer
                    Tag.IntValue = RInt()
                Case NbtType.Long
                    Tag.LongValue = RLong()
                Case NbtType.Single
                    Tag.FloatValue = RSingle()
                Case NbtType.Double
                    Tag.DoubleValue = RDouble()
                Case NbtType.String
                    Tag.StringValue = RString()
                Case NbtType.ByteArray
                    Dim Len = RInt()
                    If Len < 0 Then Throw New IOException("NBT ByteArray 长度非法")
                    Dim B(Len - 1) As Byte
                    If Len > 0 Then ReadFull(B)
                    Tag.ByteArrayValue = B
                Case NbtType.IntArray
                    Dim Len = RInt()
                    If Len < 0 Then Throw New IOException("NBT IntArray 长度非法")
                    Dim Arr(Len - 1) As Integer
                    For i As Integer = 0 To Len - 1
                        Arr(i) = RInt()
                    Next
                    Tag.IntArrayValue = Arr
                Case NbtType.LongArray
                    Dim Len = RInt()
                    If Len < 0 Then Throw New IOException("NBT LongArray 长度非法")
                    Dim Arr(Len - 1) As Long
                    For i As Integer = 0 To Len - 1
                        Arr(i) = RLong()
                    Next
                    Tag.LongArrayValue = Arr
                Case NbtType.List
                    Dim ItemT As NbtType = CType(RByte(), NbtType)
                    Dim Count = RInt()
                    If Count < 0 Then Throw New IOException("NBT List 长度非法")
                    Tag.ItemType = ItemT
                    For i As Integer = 1 To Count
                        Tag.Children.Add(ReadPayload(ItemT, ""))
                    Next
                Case NbtType.Compound
                    Do
                        Dim Child = ReadTag()
                        If Child Is Nothing Then Exit Do
                        Tag.Children.Add(Child)
                    Loop
                Case Else
                    Throw New IOException("不支持的 NBT 类型：" & T.ToString())
            End Select
            Return Tag
        End Function
    End Class

#End Region

#Region "写入器"

    Private Class NbtFullWriter
        Private ReadOnly _s As Stream

        Public Sub New(Stream As Stream)
            _s = Stream
        End Sub

        Private Sub WByte(V As Byte)
            _s.WriteByte(V)
        End Sub

        Private Sub WBytes(B As Byte())
            If B IsNot Nothing AndAlso B.Length > 0 Then _s.Write(B, 0, B.Length)
        End Sub

        Private Sub WShort(V As Short)
            Dim B() As Byte = BitConverter.GetBytes(V)
            If BitConverter.IsLittleEndian Then Array.Reverse(B)
            WBytes(B)
        End Sub

        Private Sub WInt(V As Integer)
            Dim B() As Byte = BitConverter.GetBytes(V)
            If BitConverter.IsLittleEndian Then Array.Reverse(B)
            WBytes(B)
        End Sub

        Private Sub WLong(V As Long)
            Dim B() As Byte = BitConverter.GetBytes(V)
            If BitConverter.IsLittleEndian Then Array.Reverse(B)
            WBytes(B)
        End Sub

        Private Sub WSingle(V As Single)
            Dim B() As Byte = BitConverter.GetBytes(V)
            If BitConverter.IsLittleEndian Then Array.Reverse(B)
            WBytes(B)
        End Sub

        Private Sub WDouble(V As Double)
            Dim B() As Byte = BitConverter.GetBytes(V)
            If BitConverter.IsLittleEndian Then Array.Reverse(B)
            WBytes(B)
        End Sub

        Private Sub WString(S As String)
            Dim B() As Byte = Encoding.UTF8.GetBytes(If(S, ""))
            WShort(CShort(B.Length))
            WBytes(B)
        End Sub

        ''' <summary>写带名字的 tag。</summary>
        Public Sub WriteTag(Tag As NbtTag)
            WByte(CByte(Tag.Type))
            WString(Tag.Name)
            WritePayload(Tag)
        End Sub

        Private Sub WritePayload(Tag As NbtTag)
            Select Case Tag.Type
                Case NbtType.Byte
                    WByte(Tag.ByteValue)
                Case NbtType.Short
                    WShort(Tag.ShortValue)
                Case NbtType.Integer
                    WInt(Tag.IntValue)
                Case NbtType.Long
                    WLong(Tag.LongValue)
                Case NbtType.Single
                    WSingle(Tag.FloatValue)
                Case NbtType.Double
                    WDouble(Tag.DoubleValue)
                Case NbtType.String
                    WString(Tag.StringValue)
                Case NbtType.ByteArray
                    WInt(Tag.ByteArrayValue.Length)
                    WBytes(Tag.ByteArrayValue)
                Case NbtType.IntArray
                    WInt(Tag.IntArrayValue.Length)
                    For Each V In Tag.IntArrayValue
                        WInt(V)
                    Next
                Case NbtType.LongArray
                    WInt(Tag.LongArrayValue.Length)
                    For Each V In Tag.LongArrayValue
                        WLong(V)
                    Next
                Case NbtType.List
                    WByte(CByte(Tag.ItemType))
                    WInt(Tag.Children.Count)
                    For Each Child In Tag.Children
                        WritePayload(Child)
                    Next
                Case NbtType.Compound
                    For Each Child In Tag.Children
                        WriteTag(Child)
                    Next
                    WByte(CByte(NbtType.End))
                Case Else
                    Throw New IOException("不支持写入的 NBT 类型：" & Tag.Type.ToString())
            End Select
        End Sub
    End Class

#End Region

#Region "对外接口"

    ''' <summary>从 "Data" 标签读取 level.dat（gzip 压缩）。返回 Data compound。</summary>
    Public Function ReadLevelData(Folder As String) As NbtTag
        Dim LevelPath = Path.Combine(Folder, "level.dat")
        If Not File.Exists(LevelPath) Then Throw New FileNotFoundException("缺少 level.dat", LevelPath)
        Using Fs As New FileStream(LevelPath, FileMode.Open, FileAccess.Read, FileShare.Read)
            Dim Head(1) As Byte
            Fs.Read(Head, 0, 2)
            Fs.Position = 0
            Dim Decompress As Boolean = (Head(0) = &H1F AndAlso Head(1) = &H8B)
            Using Stream As Stream = If(Decompress, DirectCast(New GZipStream(Fs, CompressionMode.Decompress), Stream), DirectCast(Fs, Stream))
                Dim Reader As New NbtFullReader(Stream)
                Dim Root = Reader.ReadTag()
                If Root Is Nothing Then Throw New IOException("level.dat 为空")
                Dim Data = Root.GetChild("Data")
                If Data Is Nothing Then Throw New IOException("level.dat 缺少 Data 标签")
                Return Data
            End Using
        End Using
    End Function

    ''' <summary>
    ''' 原子写入 level.dat：先写临时文件（gzip），备份原文件到 level.dat.pclbak，再重命名替换。
    ''' 入参 RootTag 为根 tag（含 Data），由调用方从 ReadLevelRoot 获得后修改。
    ''' </summary>
    Public Sub WriteLevelData(Folder As String, RootTag As NbtTag)
        Dim LevelPath = Path.Combine(Folder, "level.dat")
        Dim TempPath = Path.Combine(Folder, "level.dat.pcltmp")
        Dim BakPath = Path.Combine(Folder, "level.dat.pclbak")
        Using Fs As New FileStream(TempPath, FileMode.Create, FileAccess.Write, FileShare.None)
            Using Gz As New GZipStream(Fs, CompressionLevel.Optimal, True)
                Dim Writer As New NbtFullWriter(Gz)
                Writer.WriteTag(RootTag)
            End Using
        End Using
        '备份原文件（若存在）
        If File.Exists(LevelPath) Then
            If File.Exists(BakPath) Then File.Delete(BakPath)
            File.Move(LevelPath, BakPath)
        End If
        '替换
        If File.Exists(LevelPath) Then File.Delete(LevelPath)
        File.Move(TempPath, LevelPath)
    End Sub

    ''' <summary>读根 tag（含 Data），用于写入时保留完整结构。</summary>
    Public Function ReadLevelRoot(Folder As String) As NbtTag
        Dim LevelPath = Path.Combine(Folder, "level.dat")
        If Not File.Exists(LevelPath) Then Throw New FileNotFoundException("缺少 level.dat", LevelPath)
        Using Fs As New FileStream(LevelPath, FileMode.Open, FileAccess.Read, FileShare.Read)
            Dim Head(1) As Byte
            Fs.Read(Head, 0, 2)
            Fs.Position = 0
            Dim Decompress As Boolean = (Head(0) = &H1F AndAlso Head(1) = &H8B)
            Using Stream As Stream = If(Decompress, DirectCast(New GZipStream(Fs, CompressionMode.Decompress), Stream), DirectCast(Fs, Stream))
                Dim Reader As New NbtFullReader(Stream)
                Return Reader.ReadTag()
            End Using
        End Using
    End Function

    ''' <summary>从备份回滚 level.dat（写入失败时）。</summary>
    Public Sub RestoreFromBackup(Folder As String)
        Dim LevelPath = Path.Combine(Folder, "level.dat")
        Dim BakPath = Path.Combine(Folder, "level.dat.pclbak")
        If Not File.Exists(BakPath) Then Return
        If File.Exists(LevelPath) Then File.Delete(LevelPath)
        File.Move(BakPath, LevelPath)
    End Sub

#End Region

End Module
