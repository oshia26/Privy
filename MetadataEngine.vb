Imports System.Runtime.InteropServices
Imports System.Globalization
Imports System.IO.Compression
Imports System.Drawing
Imports System.Drawing.Imaging
Imports System.IO
Imports System.Text

Namespace PrivyVB
    Public Class MetadataItem
        Public Property NamaTag As String
        Public Property Nilai As String
        Public Property Sensitif As Boolean

        Public Sub New(namaTag As String, nilai As String, sensitif As Boolean)
            Me.NamaTag = namaTag
            Me.Nilai = nilai
            Me.Sensitif = sensitif
        End Sub
    End Class

    Public Class HasilScanMetadata
        Public Property FormatFile As String = "Tidak Dikenal"
        Public Property DaftarTag As New List(Of MetadataItem)()
        Public Property AdaGPS As Boolean = False
        Public Property OrientasiExif As Integer = 1

        Public ReadOnly Property JumlahSensitif As Integer
            Get
                Dim hitung As Integer = 0
                For Each item In DaftarTag
                    If item.Sensitif Then hitung += 1
                Next
                Return hitung
            End Get
        End Property
    End Class

    ''' <summary>
    ''' Parser Biner Metadata EXIF (JPEG APP1/TIFF) dan Chunk PNG (tEXt/iTXt/zTXt/eXIf)
    ''' ditulis manual dari nol tanpa library pihak ketiga.
    ''' </summary>
    Public Module MetadataEngine

        Public Function PindaiDariFile(pathFile As String) As HasilScanMetadata
            Dim rawBytes As Byte() = File.ReadAllBytes(pathFile)
            Return PindaiDariBytes(rawBytes)
        End Function

        Public Function PindaiDariBytes(data As Byte()) As HasilScanMetadata
            Dim hasil As New HasilScanMetadata()
            If data Is Nothing OrElse data.Length < 12 Then Return hasil

            ' Cek tanda pengenal biner JPEG: 0xFF 0xD8 (SOI)
            If data(0) = &HFF AndAlso data(1) = &HD8 Then
                hasil.FormatFile = "JPEG"
                PindaiSegmenJpeg(data, hasil)
            ' Cek tanda pengenal biner PNG: 89 50 4E 47 0D 0A 1A 0A
            ElseIf data(0) = &H89 AndAlso data(1) = &H50 AndAlso data(2) = &H4E AndAlso data(3) = &H47 AndAlso
                   BacaUInt32(data, 4, False) = &HD0A1A0A Then
                hasil.FormatFile = "PNG"
                PindaiChunkPng(data, hasil)
            ElseIf data(0) = &H42 AndAlso data(1) = &H4D Then
                hasil.FormatFile = "BMP"
            End If

            Return hasil
        End Function

        ' =====================================================================
        ' 1. PARSER BINER JPEG (Menelusuri segmen 0xFF 0xE1 / APP1 EXIF)
        ' =====================================================================
        Private Sub PindaiSegmenJpeg(data As Byte(), hasil As HasilScanMetadata)
            Dim pos As Integer = 2
            While pos + 4 < data.Length
                If data(pos) <> &HFF Then Exit While
                If data(pos + 1) = &HFF Then
                    pos += 1
                    Continue While
                End If
                Dim marker As Byte = data(pos + 1)
                pos += 2

                ' SOS (Start of Scan) atau EOI: data piksel dimulai, hentikan scan header
                If marker = &HDA OrElse marker = &HD9 Then Exit While
                If marker = &H01 OrElse (marker >= &HD0 AndAlso marker <= &HD7) Then Continue While

                Dim panjangSegmen As Integer = (CInt(data(pos)) << 8) Or CInt(data(pos + 1))
                If panjangSegmen < 2 Then Exit While
                Dim awalIsi As Integer = pos + 2
                Dim akhirSegmen As Integer = pos + panjangSegmen
                If akhirSegmen > data.Length Then Exit While

                ' Segmen APP1 (0xE1) yang diawali "Exif\0\0"
                If marker = &HE1 AndAlso panjangSegmen > 8 Then
                    If data(awalIsi) = Asc("E"c) AndAlso data(awalIsi + 1) = Asc("x"c) AndAlso
                       data(awalIsi + 2) = Asc("i"c) AndAlso data(awalIsi + 3) = Asc("f"c) AndAlso
                       data(awalIsi + 4) = 0 AndAlso data(awalIsi + 5) = 0 Then
                        Dim tiffStart As Integer = awalIsi + 6
                        BacaHeaderTiff(data, tiffStart, akhirSegmen, hasil)
                    End If
                ' Segmen COM (0xFE) komentar teks JPEG
                ElseIf marker = &HFE AndAlso panjangSegmen > 2 Then
                    Dim komentar As String = Encoding.UTF8.GetString(data, awalIsi, panjangSegmen - 2).Trim(Chr(0))
                    If komentar.Length > 0 Then
                        hasil.DaftarTag.Add(New MetadataItem("JPEG Comment", komentar, True))
                    End If
                End If

                pos = akhirSegmen
            End While
        End Sub

        Private Sub BacaHeaderTiff(data As Byte(), tiffStart As Integer, batasAkhir As Integer, hasil As HasilScanMetadata)
            If tiffStart + 8 > batasAkhir Then Return

            ' Cek byte order: "II" = Little-Endian, "MM" = Big-Endian
            Dim littleEndian As Boolean
            If data(tiffStart) = Asc("I"c) AndAlso data(tiffStart + 1) = Asc("I"c) Then
                littleEndian = True
            ElseIf data(tiffStart) = Asc("M"c) AndAlso data(tiffStart + 1) = Asc("M"c) Then
                littleEndian = False
            Else
                Return
            End If

            If BacaUInt16(data, tiffStart + 2, littleEndian) <> 42 Then Return
            Dim ifd0Offset As Integer = BacaOffset(data, tiffStart + 4, littleEndian, batasAkhir - tiffStart)
            If ifd0Offset < 8 Then Return
            Dim exifOffset As Integer = 0
            Dim gpsOffset As Integer = 0

            ' Telusuri IFD0 (Tag utama kamera)
            BacaIFD(data, tiffStart, tiffStart + ifd0Offset, batasAkhir, littleEndian, "IFD0", hasil, exifOffset, gpsOffset)

            ' Telusuri Sub-IFD EXIF (DateTimeOriginal, dll)
            If exifOffset >= 8 Then
                BacaIFD(data, tiffStart, tiffStart + exifOffset, batasAkhir, littleEndian, "EXIF", hasil, 0, 0)
            End If

            ' Telusuri Sub-IFD GPS (Koordinat Latitude & Longitude)
            If gpsOffset >= 8 Then
                BacaGpsIFD(data, tiffStart, tiffStart + gpsOffset, batasAkhir, littleEndian, hasil)
            End If
        End Sub

        Private Sub BacaIFD(data As Byte(), tiffStart As Integer, ifdPos As Integer, batasAkhir As Integer,
                            littleEndian As Boolean, grup As String, hasil As HasilScanMetadata,
                            ByRef exifOffset As Integer, ByRef gpsOffset As Integer)
            If ifdPos < tiffStart OrElse ifdPos + 2 > batasAkhir Then Return
            Dim jumlahEntri As Integer = BacaUInt16(data, ifdPos, littleEndian)
            Dim pos As Integer = ifdPos + 2

            For i As Integer = 0 To jumlahEntri - 1
                If pos + 12 > batasAkhir Then Exit For
                Dim tagId As Integer = BacaUInt16(data, pos, littleEndian)
                Dim tipe As Integer = BacaUInt16(data, pos + 2, littleEndian)
                Dim count As Integer = BacaOffset(data, pos + 4, littleEndian, batasAkhir - tiffStart)
                Dim valOffsetPos As Integer = pos + 8

                If grup = "IFD0" AndAlso tagId = &H8769 Then
                    exifOffset = BacaOffset(data, valOffsetPos, littleEndian, batasAkhir - tiffStart)
                ElseIf grup = "IFD0" AndAlso tagId = &H8825 Then
                    gpsOffset = BacaOffset(data, valOffsetPos, littleEndian, batasAkhir - tiffStart)
                Else
                    Dim namaTag As String = DapatkanNamaTagExif(tagId)
                    If namaTag <> "" Then
                        Dim nilaiStr As String = ""
                        If tipe = 2 Then ' ASCII string
                            nilaiStr = BacaStringExif(data, tiffStart, valOffsetPos, count, batasAkhir, littleEndian)
                        ElseIf tipe = 3 Then ' SHORT (UInt16)
                            Dim angka As Integer = BacaUInt16(data, valOffsetPos, littleEndian)
                            nilaiStr = angka.ToString()
                            If tagId = &H0112 AndAlso angka >= 1 AndAlso angka <= 8 Then
                                hasil.OrientasiExif = angka
                            End If
                        ElseIf tipe = 4 Then ' LONG (UInt32)
                            nilaiStr = BacaUInt32(data, valOffsetPos, littleEndian).ToString()
                        End If

                        If nilaiStr <> "" Then
                            Dim isSensitif As Boolean = (tagId = &H010F OrElse tagId = &H0110 OrElse
                                                         tagId = &H0131 OrElse tagId = &H0132 OrElse
                                                         tagId = &H013B OrElse tagId = &H9003 OrElse
                                                         tagId = &H9004 OrElse tagId = &HA431)
                            hasil.DaftarTag.Add(New MetadataItem(namaTag, nilaiStr, isSensitif))
                        End If
                    End If
                End If
                pos += 12
            Next
        End Sub

        Private Sub BacaGpsIFD(data As Byte(), tiffStart As Integer, gpsPos As Integer, batasAkhir As Integer,
                               littleEndian As Boolean, hasil As HasilScanMetadata)
            If gpsPos < tiffStart OrElse gpsPos + 2 > batasAkhir Then Return
            Dim jumlahEntri As Integer = BacaUInt16(data, gpsPos, littleEndian)
            Dim pos As Integer = gpsPos + 2

            Dim latRef As String = "N"
            Dim lonRef As String = "E"
            Dim latVal As Double? = Nothing
            Dim lonVal As Double? = Nothing

            For i As Integer = 0 To jumlahEntri - 1
                If pos + 12 > batasAkhir Then Exit For
                Dim tagId As Integer = BacaUInt16(data, pos, littleEndian)
                Dim count As Integer = BacaOffset(data, pos + 4, littleEndian, batasAkhir - tiffStart)
                Dim valPos As Integer = pos + 8

                If tagId = 1 Then ' GPSLatitudeRef (N/S)
                    latRef = Chr(data(valPos)).ToString()
                ElseIf tagId = 3 Then ' GPSLongitudeRef (E/W)
                    lonRef = Chr(data(valPos)).ToString()
                ElseIf (tagId = 2 OrElse tagId = 4) AndAlso count = 3 Then
                    Dim off As Integer = tiffStart + BacaOffset(data, valPos, littleEndian, batasAkhir - tiffStart)
                    If off >= tiffStart + 8 AndAlso off + 24 <= batasAkhir Then
                        Dim deg As Double = BacaRational(data, off, littleEndian)
                        Dim min As Double = BacaRational(data, off + 8, littleEndian)
                        Dim sec As Double = BacaRational(data, off + 16, littleEndian)
                        Dim dec As Double = deg + (min / 60.0) + (sec / 3600.0)
                        If tagId = 2 Then latVal = dec Else lonVal = dec
                    End If
                End If
                pos += 12
            Next

            If latVal.HasValue AndAlso lonVal.HasValue Then
                Dim lat As Double = If(latRef = "S", -latVal.Value, latVal.Value)
                Dim lon As Double = If(lonRef = "W", -lonVal.Value, lonVal.Value)
                hasil.AdaGPS = True
                hasil.DaftarTag.Add(New MetadataItem("GPS Latitude", lat.ToString("F6", CultureInfo.InvariantCulture) & " (" & latRef & ")", True))
                hasil.DaftarTag.Add(New MetadataItem("GPS Longitude", lon.ToString("F6", CultureInfo.InvariantCulture) & " (" & lonRef & ")", True))
            End If
        End Sub

        ' =====================================================================
        ' 2. PARSER BINER PNG (Menelusuri chunk tEXt, iTXt, zTXt, eXIf)
        ' =====================================================================
        Private Sub BacaTeksPng(data As Byte(), awal As Integer, akhir As Integer, tipe As String, hasil As HasilScanMetadata)
            Dim pemisah = Array.IndexOf(data, CByte(0), awal, akhir - awal)
            If pemisah <= awal Then Return
            Dim kunci = Encoding.Latin1.GetString(data, awal, pemisah - awal)
            Dim item As New MetadataItem($"PNG {tipe}: {kunci}", "(teks tidak terbaca)", True)
            hasil.DaftarTag.Add(item)
            Dim pos = pemisah + 1
            Dim terkompresi = tipe = "zTXt"
            Dim kode = Encoding.Latin1
            If tipe = "iTXt" Then
                kode = Encoding.UTF8
                If pos + 2 > akhir OrElse data(pos) > 1 OrElse data(pos + 1) <> 0 Then Return
                terkompresi = data(pos) = 1
                pos += 2
                ' Lewati kode bahasa dan terjemahan kata kunci.
                For i = 1 To 2
                    pos = Array.IndexOf(data, CByte(0), pos, akhir - pos) + 1
                    If pos = 0 Then Return
                Next
            ElseIf terkompresi Then
                If pos >= akhir OrElse data(pos) <> 0 Then Return
                pos += 1
            End If

            ' Batasi pratinjau, termasuk bila teks mengembang sangat besar.
            If terkompresi Then
                Try
                    Using ms As New MemoryStream(data, pos, akhir - pos), z As New ZLibStream(ms, CompressionMode.Decompress)
                        Dim buffer(1023) As Byte
                        Dim n = z.ReadAtLeast(buffer, buffer.Length, False)
                        item.Nilai = kode.GetString(buffer, 0, n)
                    End Using
                Catch ex As InvalidDataException
                    Return
                End Try
            Else
                item.Nilai = kode.GetString(data, pos, Math.Min(1024, akhir - pos))
            End If
            If item.Nilai.Length > 100 Then item.Nilai = item.Nilai.Substring(0, 100) & "…"
        End Sub

        Private Sub PindaiChunkPng(data As Byte(), hasil As HasilScanMetadata)
            Dim pos As Integer = 8 ' Lewati 8 byte PNG signature
            While pos + 12 <= data.Length
                If BacaUInt32(data, pos, False) > data.Length - pos - 12 Then Exit While
                Dim panjang As Integer = CInt(BacaUInt32(data, pos, False)) ' PNG selalu Big-Endian
                Dim tipeChunk As String = Encoding.ASCII.GetString(data, pos + 4, 4)
                Dim awalData As Integer = pos + 8
                Dim nextPos As Integer = awalData + panjang + 4 ' +4 untuk CRC
                If nextPos > data.Length OrElse panjang < 0 Then Exit While

                If tipeChunk = "tEXt" OrElse tipeChunk = "iTXt" OrElse tipeChunk = "zTXt" Then
                    BacaTeksPng(data, awalData, awalData + panjang, tipeChunk, hasil)
                ElseIf tipeChunk = "eXIf" Then
                    Dim sebelum = hasil.DaftarTag.Count
                    BacaHeaderTiff(data, awalData, awalData + panjang, hasil)
                    If hasil.DaftarTag.Count = sebelum Then
                        hasil.DaftarTag.Add(New MetadataItem("PNG eXIf", $"{panjang} byte", True))
                    End If
                ElseIf tipeChunk = "IEND" Then
                    Exit While
                End If

                pos = nextPos
            End While
        End Sub

        ' =====================================================================
        ' 3. PEMBERSIH METADATA (Rekonstruksi Matriks Piksel Murni + Fix Rotasi)
        ' =====================================================================
        ''' <summary>
        ''' Membuang 100% metadata EXIF/GPS/PNG dengan menyalin piksel RGB murni
        ''' ke objek Bitmap baru (dan menerapkan rotasi EXIF terlebih dahulu agar tidak miring).
        ''' </summary>
        Public Function BersihkanMetadata(sumber As Bitmap, orientasiExif As Integer) As Bitmap
            ' Buat salinan piksel murni (tanpa PropertyItems / EXIF bawaan)
            Dim bersih As New Bitmap(sumber.Width, sumber.Height, PixelFormat.Format24bppRgb)
            Using g As Graphics = Graphics.FromImage(bersih)
                g.Clear(Color.White)
                g.DrawImage(sumber, 0, 0, sumber.Width, sumber.Height)
            End Using

            ' Tangani Orientation Trap (foto kamera HP yang diputar lewat tag EXIF)
            If orientasiExif >= 2 AndAlso orientasiExif <= 8 Then
                Using bersih
                    Return AturOrientasi(bersih, orientasiExif)
                End Using
            End If
            Return bersih
        End Function

        ' Pindahkan setiap triplet BGR ke koordinat baru tanpa interpolasi.
        Private Function AturOrientasi(src As Bitmap, arah As Integer) As Bitmap
            Dim w = src.Width, h = src.Height
            Dim dst As New Bitmap(If(arah >= 5, h, w), If(arah >= 5, w, h), PixelFormat.Format24bppRgb)
            Dim a = src.LockBits(New Rectangle(Point.Empty, src.Size), ImageLockMode.ReadOnly, src.PixelFormat)
            Try
                Dim b = dst.LockBits(New Rectangle(Point.Empty, dst.Size), ImageLockMode.WriteOnly, dst.PixelFormat)
                Try
                    Dim asal(a.Stride * h - 1), tujuan(b.Stride * dst.Height - 1) As Byte
                    Marshal.Copy(a.Scan0, asal, 0, asal.Length)
                    For y = 0 To h - 1
                        For x = 0 To w - 1
                            Dim u = x, v = y
                            Select Case arah
                                Case 2 : u = w - 1 - x
                                Case 3 : u = w - 1 - x : v = h - 1 - y
                                Case 4 : v = h - 1 - y
                                Case 5 : u = y : v = x
                                Case 6 : u = h - 1 - y : v = x
                                Case 7 : u = h - 1 - y : v = w - 1 - x
                                Case 8 : u = y : v = w - 1 - x
                            End Select
                            Dim i = y * a.Stride + 3 * x
                            Dim j = v * b.Stride + 3 * u
                            For kanal = 0 To 2
                                tujuan(j + kanal) = asal(i + kanal)
                            Next
                        Next
                    Next
                    Marshal.Copy(tujuan, 0, b.Scan0, tujuan.Length)
                Finally
                    dst.UnlockBits(b)
                End Try
            Finally
                src.UnlockBits(a)
            End Try
            Return dst
        End Function

        Private Function BacaOffset(data As Byte(), pos As Integer, littleEndian As Boolean, batas As Integer) As Integer
            Dim nilai = BacaUInt32(data, pos, littleEndian)
            If nilai > batas Then Return -1
            Return CInt(nilai)
        End Function

        Private Function BacaUInt16(data As Byte(), pos As Integer, littleEndian As Boolean) As Integer
            If littleEndian Then
                Return CInt(data(pos)) Or (CInt(data(pos + 1)) << 8)
            Else
                Return (CInt(data(pos)) << 8) Or CInt(data(pos + 1))
            End If
        End Function

        Private Function BacaUInt32(data As Byte(), pos As Integer, littleEndian As Boolean) As UInteger
            If littleEndian Then
                Return CUInt(data(pos)) Or (CUInt(data(pos + 1)) << 8) Or (CUInt(data(pos + 2)) << 16) Or (CUInt(data(pos + 3)) << 24)
            Else
                Return (CUInt(data(pos)) << 24) Or (CUInt(data(pos + 1)) << 16) Or (CUInt(data(pos + 2)) << 8) Or CUInt(data(pos + 3))
            End If
        End Function

        Private Function BacaRational(data As Byte(), pos As Integer, littleEndian As Boolean) As Double
            Dim num As Double = BacaUInt32(data, pos, littleEndian)
            Dim den As Double = BacaUInt32(data, pos + 4, littleEndian)
            If den = 0 Then Return 0.0
            Return num / den
        End Function

        Private Function BacaStringExif(data As Byte(), tiffStart As Integer, valOffsetPos As Integer,
                                        count As Integer, batasAkhir As Integer, littleEndian As Boolean) As String
            Dim startIdx As Integer
            If count <= 4 Then
                startIdx = valOffsetPos
            Else
                startIdx = tiffStart + BacaOffset(data, valOffsetPos, littleEndian, batasAkhir - tiffStart)
            End If
            If startIdx < tiffStart OrElse count > batasAkhir - startIdx OrElse count <= 0 Then Return ""
            Return Encoding.UTF8.GetString(data, startIdx, count).Trim(Chr(0)).Trim()
        End Function

        Private Function DapatkanNamaTagExif(tagId As Integer) As String
            Select Case tagId
                Case &H010F : Return "Kamera (Make)"
                Case &H0110 : Return "Model Perangkat"
                Case &H0112 : Return "Orientasi EXIF"
                Case &H0131 : Return "Software"
                Case &H0132 : Return "Tanggal Modifikasi"
                Case &H013B : Return "Pemilik / Artist"
                Case &H8298 : Return "Hak Cipta"
                Case &H9003 : Return "Tanggal Foto Asli"
                Case &H9004 : Return "Tanggal Digitalisasi"
                Case &HA431 : Return "Nomor Seri Kamera"
                Case Else : Return ""
            End Select
        End Function

    End Module
End Namespace
