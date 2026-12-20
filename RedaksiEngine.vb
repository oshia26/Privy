Imports System.Drawing
Imports System.Drawing.Imaging
Imports System.Runtime.InteropServices

Namespace PrivyVB
    Public Enum ModeRedaksi
        Mosaik
        Blur
        Blackout
    End Enum

    ''' <summary>
    ''' Modul Sensor Visual (Redaction) dengan algoritma pengolahan citra spasial
    ''' yang ditulis manual di level piksel RGB (tanpa library pihak ketiga).
    ''' </summary>
    Public Module RedaksiEngine

        Public Sub TerapkanSensor(bmp As Bitmap, area As Rectangle, mode As ModeRedaksi, intensitas As Integer)
            ' Pastikan area berada di dalam batas dimensi gambar
            Dim batasGambar As New Rectangle(0, 0, bmp.Width, bmp.Height)
            Dim roi As Rectangle = Rectangle.Intersect(batasGambar, area)
            If roi.Width <= 0 OrElse roi.Height <= 0 Then Return

            Select Case mode
                Case ModeRedaksi.Mosaik
                    TerapkanMosaik(bmp, roi, Math.Max(4, intensitas))
                Case ModeRedaksi.Blur
                    TerapkanBoxBlur(bmp, roi, Math.Max(1, intensitas))
                Case ModeRedaksi.Blackout
                    TerapkanBlackout(bmp, roi)
            End Select
        End Sub

        ' =====================================================================
        ' 1. ALGORITMA MOSAIK / PIXELATE (Spatial Subsampling Blok B x B)
        '    Menghitung rata-rata R, G, B pada setiap blok lalu menimpa pikselnya.
        ' =====================================================================
        Public Sub TerapkanMosaik(bmp As Bitmap, roi As Rectangle, ukuranBlok As Integer)
            Dim data As BitmapData = bmp.LockBits(
                New Rectangle(0, 0, bmp.Width, bmp.Height),
                ImageLockMode.ReadWrite,
                PixelFormat.Format24bppRgb)

            Try
                Dim stride As Integer = data.Stride
                Dim totalBytes As Integer = Math.Abs(stride) * bmp.Height
                Dim buffer(totalBytes - 1) As Byte
                Marshal.Copy(data.Scan0, buffer, 0, totalBytes)

                ' Iterasi per blok B x B di dalam area seleksi (ROI)
                For by As Integer = roi.Top To roi.Bottom - 1 Step ukuranBlok
                    For bx As Integer = roi.Left To roi.Right - 1 Step ukuranBlok
                        Dim yEnd As Integer = Math.Min(by + ukuranBlok - 1, roi.Bottom - 1)
                        Dim xEnd As Integer = Math.Min(bx + ukuranBlok - 1, roi.Right - 1)

                        Dim sumR As Long = 0
                        Dim sumG As Long = 0
                        Dim sumB As Long = 0
                        Dim jumlahPiksel As Long = 0

                        ' Tahap 1: Hitung jumlah R, G, B di dalam blok
                        For y As Integer = by To yEnd
                            Dim rowOffset As Integer = y * stride
                            For x As Integer = bx To xEnd
                                Dim idx As Integer = rowOffset + (x * 3)
                                sumB += buffer(idx)
                                sumG += buffer(idx + 1)
                                sumR += buffer(idx + 2)
                                jumlahPiksel += 1
                            Next
                        Next

                        ' Tahap 2: Hitung rata-rata warna blok
                        Dim avgB As Byte = CByte(sumB \ jumlahPiksel)
                        Dim avgG As Byte = CByte(sumG \ jumlahPiksel)
                        Dim avgR As Byte = CByte(sumR \ jumlahPiksel)

                        ' Tahap 3: Timpa seluruh piksel di blok dengan warna rata-rata
                        For y As Integer = by To yEnd
                            Dim rowOffset As Integer = y * stride
                            For x As Integer = bx To xEnd
                                Dim idx As Integer = rowOffset + (x * 3)
                                buffer(idx) = avgB
                                buffer(idx + 1) = avgG
                                buffer(idx + 2) = avgR
                            Next
                        Next
                    Next
                Next

                Marshal.Copy(buffer, 0, data.Scan0, totalBytes)
            Finally
                bmp.UnlockBits(data)
            End Try
        End Sub

        ' =====================================================================
        ' 2. ALGORITMA BLUR (Low-Pass Spatial Convolution Filter 2-Pass)
        '    Merata-ratakan piksel tetangga dalam radius R (horizontal + vertikal).
        ' =====================================================================
        Public Sub TerapkanBoxBlur(bmp As Bitmap, roi As Rectangle, radius As Integer)
            Dim data As BitmapData = bmp.LockBits(
                New Rectangle(0, 0, bmp.Width, bmp.Height),
                ImageLockMode.ReadWrite,
                PixelFormat.Format24bppRgb)

            Try
                Dim stride As Integer = data.Stride
                Dim totalBytes As Integer = Math.Abs(stride) * bmp.Height
                Dim src(totalBytes - 1) As Byte
                Dim temp(totalBytes - 1) As Byte
                Marshal.Copy(data.Scan0, src, 0, totalBytes)
                ' Pass Horizontal: rata-rata tetangga kiri-kanan dalam jarak [-radius, +radius]
                For y As Integer = roi.Top To roi.Bottom - 1
                    Dim rowOffset As Integer = y * stride
                    For x As Integer = roi.Left To roi.Right - 1
                        Dim sumB As Integer = 0, sumG As Integer = 0, sumR As Integer = 0
                        Dim count As Integer = 0
                        Dim kMin As Integer = Math.Max(roi.Left, x - radius)
                        Dim kMax As Integer = Math.Min(roi.Right - 1, x + radius)

                        For kx As Integer = kMin To kMax
                            Dim idx As Integer = rowOffset + (kx * 3)
                            sumB += src(idx)
                            sumG += src(idx + 1)
                            sumR += src(idx + 2)
                            count += 1
                        Next

                        Dim outIdx As Integer = rowOffset + (x * 3)
                        temp(outIdx) = CByte(sumB \ count)
                        temp(outIdx + 1) = CByte(sumG \ count)
                        temp(outIdx + 2) = CByte(sumR \ count)
                    Next
                Next

                ' Pass Vertikal: rata-rata tetangga atas-bawah dalam jarak [-radius, +radius]
                For y As Integer = roi.Top To roi.Bottom - 1
                    Dim rowOffset As Integer = y * stride
                    Dim kMin As Integer = Math.Max(roi.Top, y - radius)
                    Dim kMax As Integer = Math.Min(roi.Bottom - 1, y + radius)

                    For x As Integer = roi.Left To roi.Right - 1
                        Dim sumB As Integer = 0, sumG As Integer = 0, sumR As Integer = 0
                        Dim count As Integer = 0

                        For ky As Integer = kMin To kMax
                            Dim idx As Integer = (ky * stride) + (x * 3)
                            sumB += temp(idx)
                            sumG += temp(idx + 1)
                            sumR += temp(idx + 2)
                            count += 1
                        Next

                        Dim outIdx As Integer = rowOffset + (x * 3)
                        src(outIdx) = CByte(sumB \ count)
                        src(outIdx + 1) = CByte(sumG \ count)
                        src(outIdx + 2) = CByte(sumR \ count)
                    Next
                Next

                Marshal.Copy(src, 0, data.Scan0, totalBytes)
            Finally
                bmp.UnlockBits(data)
            End Try
        End Sub

        ' =====================================================================
        ' 3. ALGORITMA BLACKOUT (Penimpaan Piksel Solid RGB 0, 0, 0)
        ' =====================================================================
        Public Sub TerapkanBlackout(bmp As Bitmap, roi As Rectangle)
            Dim data As BitmapData = bmp.LockBits(
                New Rectangle(0, 0, bmp.Width, bmp.Height),
                ImageLockMode.ReadWrite,
                PixelFormat.Format24bppRgb)

            Try
                Dim stride As Integer = data.Stride
                Dim totalBytes As Integer = Math.Abs(stride) * bmp.Height
                Dim buffer(totalBytes - 1) As Byte
                Marshal.Copy(data.Scan0, buffer, 0, totalBytes)

                For y As Integer = roi.Top To roi.Bottom - 1
                    Dim rowOffset As Integer = y * stride
                    For x As Integer = roi.Left To roi.Right - 1
                        Dim idx As Integer = rowOffset + (x * 3)
                        buffer(idx) = 0     ' Blue
                        buffer(idx + 1) = 0 ' Green
                        buffer(idx + 2) = 0 ' Red
                    Next
                Next

                Marshal.Copy(buffer, 0, data.Scan0, totalBytes)
            Finally
                bmp.UnlockBits(data)
            End Try
        End Sub

    End Module
End Namespace
