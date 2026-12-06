Imports System.IO
Imports System.Text

''' <summary>
''' 轻量 NBT（Named Binary Tag）读写，仅实现 Minecraft servers.dat 所需的最小子集：
''' TAG_Byte(1)/TAG_String(8)/TAG_List(9)/TAG_Compound(10)，支持 GZip 压缩。
''' 用于 CE 服务器管理页移植，避免引入第三方库。
''' </summary>
Module ModNbt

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

    ''' <summary>servers.dat 里的一台服务器。</summary>
    Public Class ServerInfo
        Public Property Name As String = ""
        Public Property Ip As String = ""
        Public Property Icon As String = ""
    End Class

    ''' <summary>读取 servers.dat，返回服务器列表。文件为未压缩 NBT，根下 "servers" 是 TAG_List。</summary>
    Public Function ReadServers(Path As String) As List(Of ServerInfo)
        Dim Result As New List(Of ServerInfo)
        If Not File.Exists(Path) Then Return Result
        Using Fs As New FileStream(Path, FileMode.Open, FileAccess.Read, FileShare.Read)
            Dim Reader As New NbtReader(Fs)
            Dim Root = Reader.ReadCompound()
            If Root Is Nothing OrElse Not Root.ContainsKey("servers") Then Return Result
            Dim List = TryCast(Root("servers"), NbtListValue)
            If List Is Nothing Then Return Result
            For Each Item In List.Items
                Dim Comp = TryCast(Item, NbtCompoundValue)
                If Comp Is Nothing Then Continue For
                Dim S As New ServerInfo With {
                    .Name = GetStr(Comp, "name"),
                    .Ip = GetStr(Comp, "ip"),
                    .Icon = GetStr(Comp, "icon")
                }
                Result.Add(S)
            Next
        End Using
        Return Result
    End Function

    ''' <summary>把服务器列表写回 servers.dat（未压缩 NBT，保持 Minecraft 可读格式）。</summary>
    Public Sub WriteServers(Path As String, Servers As List(Of ServerInfo))
        Dim Dir As String = System.IO.Path.GetDirectoryName(Path)
        If Not Directory.Exists(Dir) Then Directory.CreateDirectory(Dir)
        Using Fs As New FileStream(Path, FileMode.Create, FileAccess.Write, FileShare.None)
            Dim W As New NbtWriter(Fs)
            W.WriteCompoundBegin("")
            W.WriteListBegin("servers", NbtType.Compound, Servers.Count)
            For Each S In Servers
                W.WriteCompoundBeginNothing()
                W.WriteString("name", S.Name)
                W.WriteString("ip", S.Ip)
                If Not String.IsNullOrEmpty(S.Icon) Then W.WriteString("icon", S.Icon)
                W.WriteTagEnd()
            Next
            'TAG_List 靠 count 计数，无终止符；只需补根 compound 的 TAG_End
            W.WriteCompoundEnd()
        End Using
    End Sub

    Private Function GetStr(Comp As NbtCompoundValue, Key As String) As String
        If Comp.ContainsKey(Key) Then
            Dim V = TryCast(Comp(Key), NbtStringValue)
            If V IsNot Nothing Then Return V.Value
        End If
        Return ""
    End Function

#Region "NBT 值类型"

    Public Class NbtValue
    End Class

    Public Class NbtStringValue
        Inherits NbtValue
        Public Property Value As String = ""
    End Class

    Public Class NbtByteValue
        Inherits NbtValue
        Public Property Value As Byte
    End Class

    Public Class NbtListValue
        Inherits NbtValue
        Public Property ItemType As NbtType
        Public Property Items As New List(Of NbtValue)
    End Class

    Public Class NbtCompoundValue
        Inherits NbtValue
        Public Property Fields As New Dictionary(Of String, NbtValue)
        Public Function ContainsKey(Key As String) As Boolean
            Return Fields.ContainsKey(Key)
        End Function
        Public Default Property Item(Key As String) As NbtValue
            Get
                Return Fields(Key)
            End Get
            Set(value As NbtValue)
                Fields(Key) = value
            End Set
        End Property
    End Class

#End Region

#Region "读取器"

    Private Class NbtReader
        Private ReadOnly _stream As Stream

        Public Sub New(Stream As Stream)
            _stream = Stream
            'servers.dat 通常未压缩；若是 GZip 则自动解包
            Dim B(1) As Byte
            _stream.Read(B, 0, 2)
            _stream.Position = 0
            If B(0) = &H1F AndAlso B(1) = &H8B Then
                Dim Gz As New GZipStream(_stream, CompressionMode.Decompress)
                _inner = Gz
            Else
                _inner = _stream
            End If
        End Sub

        Private ReadOnly _inner As Stream

        Private Function ReadByte() As Byte
            Dim B(0) As Byte
            _inner.Read(B, 0, 1)
            Return B(0)
        End Function

        Private Function ReadUShort() As UShort
            Dim B(1) As Byte
            _inner.Read(B, 0, 2)
            Return BitConverter.ToUInt16(If(BitConverter.IsLittleEndian, New Byte() {B(1), B(0)}, B), 0)
        End Function

        Private Function ReadInt() As Integer
            Dim B(3) As Byte
            _inner.Read(B, 0, 4)
            Return BitConverter.ToInt32(If(BitConverter.IsLittleEndian, New Byte() {B(3), B(2), B(1), B(0)}, B), 0)
        End Function

        Private Function ReadString() As String
            Dim Len As Integer = ReadUShort()
            Dim B(Len - 1) As Byte
            If Len > 0 Then _inner.Read(B, 0, Len)
            Return Encoding.UTF8.GetString(B)
        End Function

        ''' <summary>读一个带名字的 tag（名字由调用方已跳过或不需要）。</summary>
        Private Function ReadPayload(T As NbtType) As NbtValue
            Select Case T
                Case NbtType.Byte
                    Return New NbtByteValue With {.Value = ReadByte()}
                Case NbtType.String
                    Return New NbtStringValue With {.Value = ReadString()}
                Case NbtType.List
                    Dim ItemType As NbtType = CType(ReadByte(), NbtType)
                    Dim Count As Integer = ReadInt()
                    Dim L As New NbtListValue With {.ItemType = ItemType}
                    For i As Integer = 1 To Count
                        L.Items.Add(ReadPayload(ItemType))
                    Next
                    Return L
                Case NbtType.Compound
                    Dim C As New NbtCompoundValue
                    Do
                        Dim ChildType As NbtType = CType(ReadByte(), NbtType)
                        If ChildType = NbtType.End Then Exit Do
                        Dim Name As String = ReadString()
                        C.Fields(Name) = ReadPayload(ChildType)
                    Loop
                    Return C
                Case Else
                    Throw New IOException("不支持的 NBT 类型：" & T.ToString())
            End Select
        End Function

        Public Function ReadCompound() As NbtCompoundValue
            Dim T As NbtType = CType(ReadByte(), NbtType)
            If T <> NbtType.Compound Then Return Nothing
            '根 compound 的名字
            ReadString()
            Return TryCast(ReadPayload(NbtType.Compound), NbtCompoundValue)
        End Function
    End Class

#End Region

#Region "写入器"

    Private Class NbtWriter
        Private ReadOnly _stream As Stream

        Public Sub New(Stream As Stream)
            _stream = Stream
        End Sub

        Private Sub WByte(B As Byte)
            _stream.WriteByte(B)
        End Sub

        Private Sub WString(S As String)
            Dim B() As Byte = Encoding.UTF8.GetBytes(If(S, ""))
            Dim L As Integer = B.Length
            WByte(CByte(L And &HFF))
            WByte(CByte((L >> 8) And &HFF))
            If L > 0 Then _stream.Write(B, 0, L)
        End Sub

        Private Sub WInt(V As Integer)
            Dim B() As Byte = BitConverter.GetBytes(V)
            If BitConverter.IsLittleEndian Then Array.Reverse(B)
            _stream.Write(B, 0, 4)
        End Sub

        Private Sub WPayload(T As NbtType, TagName As String)
            Select Case T
                Case NbtType.Compound
                    WByte(CByte(NbtType.Compound))
                    WString(TagName)
                    '子项由调用方写，最后写 TAG_End
                Case NbtType.List
                    WByte(CByte(NbtType.List))
                    WString(TagName)
                Case Else
                    Throw New IOException("不支持写入的 NBT 类型：" & T.ToString())
            End Select
        End Sub

        Public Sub WriteCompoundBegin(Name As String)
            WByte(CByte(NbtType.Compound))
            WString(Name)
        End Sub

        ''' <summary>写 TAG_List 内的 compound 元素：只有类型字节，不写名字（NBT 列表元素无名字）。</summary>
        Public Sub WriteCompoundBeginNothing()
            WByte(CByte(NbtType.Compound))
        End Sub

        Public Sub WriteListBegin(Name As String, ItemType As NbtType, Count As Integer)
            WByte(CByte(NbtType.List))
            WString(Name)
            WByte(CByte(ItemType))
            WInt(Count)
        End Sub

        Public Sub WriteString(Name As String, Value As String)
            WByte(CByte(NbtType.String))
            WString(Name)
            WString(Value)
        End Sub

        Public Sub WriteTagEnd()
            WByte(CByte(NbtType.End))
        End Sub

        Public Sub WriteCompoundEnd()
            WByte(CByte(NbtType.End))
        End Sub
    End Class

#End Region

End Module
