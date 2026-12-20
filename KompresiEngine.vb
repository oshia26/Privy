Imports System.Drawing
Imports System.Drawing.Imaging
Imports System.IO

Namespace PrivyVB
    Public Class HasilKompresi
        Public Property BytesHasil As Byte()
        Public Property UkuranAsliBytes As Long
        Public Property UkuranHasilBytes As Long
        Public Property PersenHemat As Double
        Public Property SisaTagMetadata As Integer
    End Class

    ''' <summary>
    ''' Modul Kompresi Citra (Lossy JPEG dengan Quality Factor 10-100% & Lossless PNG)
    ''' sekaligus Verifikasi Mandiri bahwa hasil ekspor bebas metadata EXIF/PNG.
    ''' </summary>
    Public Module KompresiEngine

        Public Function KompresDanVerifikasi(bmp As Bitmap, formatOutput As String, qualityJpeg As Integer, ukuranAsli As Long) As HasilKompresi
            Using ms As New MemoryStream()
                If formatOutput.ToUpperInvariant() = "PNG" Then
                    ' Kompresi Lossless PNG (DEFLATE: LZ77 + Huffman)
                    bmp.Save(ms, ImageFormat.Png)
                Else
                    ' Kompresi Lossy JPEG dengan Quality Factor (kuantisasi DCT)
                    Dim jpegCodec As ImageCodecInfo = CariCodec("image/jpeg")
                    Using encParams As New EncoderParameters(1)
                        encParams.Param(0) = New EncoderParameter(Encoder.Quality, CLng(Math.Clamp(qualityJpeg, 10, 100)))
                        bmp.Save(ms, jpegCodec, encParams)
                    End Using
                End If

                Dim outputBytes As Byte() = ms.ToArray()

                ' Verifikasi mandiri: pindai ulang hasil bytes dengan parser kita sendiri
                Dim hasilVerifikasi As HasilScanMetadata = MetadataEngine.PindaiDariBytes(outputBytes)

                Dim hemat As Double = 0.0
                If ukuranAsli > 0 Then
                    hemat = (1.0 - (CDbl(outputBytes.Length) / CDbl(ukuranAsli))) * 100.0
                End If

                Return New HasilKompresi With {
                    .BytesHasil = outputBytes,
                    .UkuranAsliBytes = ukuranAsli,
                    .UkuranHasilBytes = outputBytes.Length,
                    .PersenHemat = hemat,
                    .SisaTagMetadata = hasilVerifikasi.DaftarTag.Count
                }
            End Using
        End Function

        Public Function FormatUkuranFile(bytes As Long) As String
            If bytes >= 1024L * 1024L Then
                Return (bytes / (1024.0 * 1024.0)).ToString("F2") & " MB"
            ElseIf bytes >= 1024L Then
                Return (bytes / 1024.0).ToString("F1") & " KB"
            Else
                Return bytes.ToString() & " B"
            End If
        End Function

        Private Function CariCodec(mimeType As String) As ImageCodecInfo
            For Each codec In ImageCodecInfo.GetImageEncoders()
                If codec.MimeType.Equals(mimeType, StringComparison.OrdinalIgnoreCase) Then
                    Return codec
                End If
            Next
            Return Nothing
        End Function

    End Module
End Namespace
