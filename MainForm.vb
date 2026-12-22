Imports System.Drawing
Imports System.Drawing.Drawing2D
Imports System.IO
Imports System.Windows.Forms

Namespace PrivyVB
    Public Class MainForm
        Inherits Form

        ' State Citra & Riwayat Undo
        Private _hasil As HasilKompresi
        Private _pathAsli As String = ""
        Private _ukuranAsliBytes As Long = 0
        Private _gambarAsli As Bitmap = Nothing
        Private _gambarAktif As Bitmap = Nothing
        Private _undoStack As New Stack(Of (Gambar As Bitmap, Bersih As Boolean))()
        Private _scanTerakhir As HasilScanMetadata = Nothing
        Private _metadataSudahDibersihkan As Boolean = False

        ' State Seleksi Mouse (Redaksi)
        Private _sedangDrag As Boolean = False
        Private _titikAwal As Point
        Private _kotakSeleksiLayar As Rectangle = Rectangle.Empty

        ' Kontrol UI Utama
        Private _pbKanvas As PictureBox
        Private _lblInfoGambar As Label
        Private _btnUndo As Button
        Private _btnReset As Button
        Private _btnSimpan As Button

        ' Panel Metadata
        Private _lblStatusMeta As Label
        Private _lvMetadata As ListView
        Private _btnBersihkanMeta As Button

        ' Panel Redaksi
        Private _rbMosaik As RadioButton
        Private _rbBlur As RadioButton
        Private _rbBlackout As RadioButton
        Private _tbIntensitas As TrackBar
        Private _lblIntensitas As Label

        ' Panel Kompresi
        Private _cbFormat As ComboBox
        Private _tbQuality As TrackBar
        Private _lblQuality As Label
        Private _lblEstimasiUkuran As Label

        Public Sub New()
            SuspendLayout()
            InitializeUI()
            ResumeLayout(True)
            Dim layar = Screen.FromControl(Me).WorkingArea.Size
            Size = New Size(Math.Min(Width, layar.Width), Math.Min(Height, layar.Height))
        End Sub

        Private Sub InitializeUI()
            Me.Text = "PRIVY — Pembersih metadata dan sensor visual"
            Me.Icon = System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath)
            Me.AutoScaleDimensions = New SizeF(96, 96)
            Me.AutoScaleMode = AutoScaleMode.Dpi
            Me.Size = New Size(1200, 740)
            Me.MinimumSize = New Size(740, 450)
            Me.StartPosition = FormStartPosition.CenterScreen
            Me.BackColor = Color.FromArgb(244, 246, 250)
            Me.Font = New Font("Segoe UI", 9.5F)
            Me.AllowDrop = True
            Me.KeyPreview = True

            AddHandler Me.DragEnter, AddressOf OnFormDragEnter
            AddHandler Me.DragDrop, AddressOf OnFormDragDrop
            AddHandler Me.KeyDown, Sub(s, e)
                                       If e.Control AndAlso e.KeyCode = Keys.Z Then
                                           OnUndo(s, EventArgs.Empty)
                                       End If
                                   End Sub

            ' =================================================================
            ' TOP BAR
            ' =================================================================
            Dim topBar As New Panel With {
                .Dock = DockStyle.Top,
                .Height = 58,
                .BackColor = Color.FromArgb(27, 54, 93),
                .Padding = New Padding(14, 10, 14, 10)
            }

            Dim logo As New PictureBox With {
                .Image = Me.Icon.ToBitmap(), .SizeMode = PictureBoxSizeMode.Zoom,
                .Size = New Size(34, 34), .Location = New Point(14, 12)
            }
            Dim lblBrand As New Label With {
                .Text = "PRIVY",
                .ForeColor = Color.White,
                .Font = New Font("Segoe UI", 15.0F, FontStyle.Bold),
                .AutoSize = True,
                .Location = New Point(52, 14)
            }
            Dim lblTagline As New Label With {
                .Text = "Privasi gambar",
                .ForeColor = Color.FromArgb(203, 213, 225),
                .Font = New Font("Segoe UI", 9.5F),
                .AutoSize = True,
                .Location = New Point(132, 20)
            }

            Dim flowBtns As New FlowLayoutPanel With {
                .Dock = DockStyle.Right,
                .AutoSize = True,
                .FlowDirection = FlowDirection.LeftToRight,
                .WrapContents = False,
                .BackColor = Color.Transparent,
                .Padding = New Padding(0, 2, 0, 0)
            }

            Dim btnBuka As Button = BuatTombolToolbar("Buka Gambar", Color.FromArgb(46, 80, 125), 120)
            AddHandler btnBuka.Click, AddressOf OnBukaGambar

            _btnUndo = BuatTombolToolbar("Undo", Color.FromArgb(71, 85, 105), 76)
            _btnUndo.Enabled = False
            AddHandler _btnUndo.Click, AddressOf OnUndo

            _btnReset = BuatTombolToolbar("Reset", Color.FromArgb(71, 85, 105), 76)
            _btnReset.Enabled = False
            AddHandler _btnReset.Click, AddressOf OnReset

            _btnSimpan = BuatTombolToolbar("Simpan Hasil", Color.FromArgb(14, 124, 123), 126)
            _btnSimpan.Enabled = False
            AddHandler _btnSimpan.Click, AddressOf OnSimpanHasil

            flowBtns.Controls.AddRange({btnBuka, _btnUndo, _btnReset, _btnSimpan})
            topBar.Controls.AddRange({logo, lblBrand, lblTagline, flowBtns})

            ' =================================================================
            ' RIGHT SIDEBAR (3 Pilar Privy)
            ' =================================================================
            Dim sidebar As New Panel With {
                .Dock = DockStyle.Right, .Width = 364, .BackColor = Color.White,
                .Padding = New Padding(14, 8, 14, 10), .AutoScroll = True
            }
            Dim alat As New TableLayoutPanel With {
                .Dock = DockStyle.Top, .ColumnCount = 1, .Height = 518
            }
            alat.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
            sidebar.Controls.Add(alat)
            AddHandler sidebar.ClientSizeChanged, Sub(sender, e)
                                                      alat.Height = Math.Max(sidebar.LogicalToDeviceUnits(518),
                                                                             sidebar.ClientSize.Height - sidebar.Padding.Vertical)
                                                  End Sub
            TambahBaris(alat, Judul("01    Metadata"))
            _lblStatusMeta = Keterangan("Belum ada gambar")
            TambahBaris(alat, _lblStatusMeta)
            _lvMetadata = New ListView With {
                .View = View.Details, .FullRowSelect = True, .BorderStyle = BorderStyle.FixedSingle,
                .Font = New Font("Segoe UI", 9), .ShowItemToolTips = True, .Dock = DockStyle.Fill
            }
            _lvMetadata.Columns.Add("Tag", 132)
            _lvMetadata.Columns.Add("Nilai", 170)
            AddHandler _lvMetadata.Resize, Sub()
                                              Dim lebar = _lvMetadata.ClientSize.Width - SystemInformation.VerticalScrollBarWidth
                                              If lebar < 80 Then Return
                                              _lvMetadata.Columns(0).Width = CInt(lebar * 0.45)
                                              _lvMetadata.Columns(1).Width = lebar - _lvMetadata.Columns(0).Width - 2
                                          End Sub
            TambahBaris(alat, _lvMetadata, True)
            _btnBersihkanMeta = BuatTombolToolbar("Hapus Metadata && Perbaiki Orientasi", Color.FromArgb(27, 54, 93), 310)
            _btnBersihkanMeta.Enabled = False
            _btnBersihkanMeta.Margin = New Padding(3, 5, 3, 4)
            AddHandler _btnBersihkanMeta.Click, AddressOf OnBersihkanMetadata
            TambahBaris(alat, _btnBersihkanMeta)

            TambahBaris(alat, Judul("02    Sensor visual"))
            Dim pilihan As New FlowLayoutPanel With {.AutoSize = True, .Margin = Padding.Empty}
            _rbMosaik = New RadioButton With {.Text = "Mosaik", .AutoSize = True, .Checked = True}
            _rbBlur = New RadioButton With {.Text = "Blur", .AutoSize = True}
            _rbBlackout = New RadioButton With {.Text = "Blackout", .AutoSize = True}
            pilihan.Controls.AddRange({_rbMosaik, _rbBlur, _rbBlackout})
            TambahBaris(alat, pilihan)
            _lblIntensitas = Keterangan("Ukuran blok   16 px")
            _tbIntensitas = BuatSlider(6, 36, 16)
            AddHandler _tbIntensitas.ValueChanged, Sub(sender, e) PerbaruiIntensitas()
            AddHandler _rbBlur.CheckedChanged, Sub(sender, e) PerbaruiIntensitas()
            AddHandler _rbBlackout.CheckedChanged, Sub(sender, e) PerbaruiIntensitas()
            TambahBaris(alat, _lblIntensitas)
            TambahBaris(alat, _tbIntensitas)

            TambahBaris(alat, Judul("03    Kompresi && ekspor"))
            _cbFormat = New ComboBox With {.DropDownStyle = ComboBoxStyle.DropDownList}
            _cbFormat.Items.AddRange({"JPEG (lossy)", "PNG (lossless)"})
            _cbFormat.SelectedIndex = 0
            _lblQuality = Keterangan("Kualitas JPEG   82%")
            _tbQuality = BuatSlider(10, 100, 82)
            AddHandler _cbFormat.SelectedIndexChanged, Sub(sender, e) PerbaruiEstimasiKompresi()
            AddHandler _tbQuality.ValueChanged, Sub(sender, e) PerbaruiEstimasiKompresi()
            _lblEstimasiUkuran = Keterangan("Ukuran asli dan hasil ekspor" & vbCrLf & "akan muncul di sini.")
            _lblEstimasiUkuran.ForeColor = Color.FromArgb(10, 106, 100)
            TambahBaris(alat, _cbFormat)
            TambahBaris(alat, _lblQuality)
            TambahBaris(alat, _tbQuality)
            TambahBaris(alat, _lblEstimasiUkuran)

            Dim mainArea As New Panel With {
                .Dock = DockStyle.Fill,
                .Padding = New Padding(14)
            }

            _lblInfoGambar = New Label With {
                .Dock = DockStyle.Bottom,
                .Height = 28,
                .Text = "JPEG, PNG atau BMP", .AutoEllipsis = True, .UseMnemonic = False,
                .ForeColor = Color.FromArgb(71, 85, 105),
                .TextAlign = ContentAlignment.MiddleLeft
            }

            _pbKanvas = New PictureBox With {
                .Dock = DockStyle.Fill,
                .BackColor = Color.FromArgb(30, 41, 59),
                .SizeMode = PictureBoxSizeMode.Zoom,
                .Cursor = Cursors.Cross
            }
            AddHandler _pbKanvas.MouseDown, AddressOf OnKanvasMouseDown
            AddHandler _pbKanvas.MouseMove, AddressOf OnKanvasMouseMove
            AddHandler _pbKanvas.MouseUp, AddressOf OnKanvasMouseUp
            AddHandler _pbKanvas.Paint, AddressOf OnKanvasPaint

            mainArea.Controls.Add(_pbKanvas)
            mainArea.Controls.Add(_lblInfoGambar)

            Me.Controls.Add(mainArea)
            Me.Controls.Add(sidebar)
            Me.Controls.Add(topBar)
        End Sub

        Private Shared Sub TambahBaris(panel As TableLayoutPanel, kontrol As Control, Optional isiSisa As Boolean = False)
            Dim baris = panel.RowCount
            panel.RowCount += 1
            If isiSisa Then
                panel.RowStyles.Add(New RowStyle(SizeType.Percent, 100))
            Else
                panel.RowStyles.Add(New RowStyle(SizeType.AutoSize))
                kontrol.Dock = DockStyle.Top
            End If
            panel.Controls.Add(kontrol, 0, baris)
        End Sub

        Private Shared Function Keterangan(teks As String) As Label
            Return New Label With {.Text = teks, .AutoSize = True, .Margin = New Padding(3, 3, 3, 4),
                                   .ForeColor = Color.FromArgb(65, 81, 102)}
        End Function

        Private Shared Function Judul(teks As String) As Label
            Dim label = Keterangan(teks)
            label.Font = New Font("Segoe UI", 11, FontStyle.Bold)
            label.ForeColor = Color.FromArgb(27, 54, 93)
            label.Margin = New Padding(3, 9, 3, 3)
            Return label
        End Function

        Private Shared Function BuatSlider(min As Integer, max As Integer, nilai As Integer) As TrackBar
            Return New TrackBar With {.Minimum = min, .Maximum = max, .Value = nilai,
                                      .AutoSize = False, .Height = 30, .TickStyle = TickStyle.None}
        End Function

        Private Sub PerbaruiIntensitas()
            _tbIntensitas.Enabled = Not _rbBlackout.Checked
            Dim jenis = If(_rbBlur.Checked, "Radius", "Ukuran blok")
            _lblIntensitas.Text = If(_rbBlackout.Checked, "Hitam penuh", $"{jenis}   {_tbIntensitas.Value} px")
        End Sub

        Private Function BuatTombolToolbar(teks As String, warna As Color, lebar As Integer) As Button
            Dim btn As New Button With {
                .Text = teks,
                .BackColor = warna,
                .ForeColor = Color.White,
                .FlatStyle = FlatStyle.Flat,
                .Font = New Font("Segoe UI", 9.0F, FontStyle.Bold),
                .Size = New Size(lebar, 34),
                .Margin = New Padding(6, 0, 0, 0),
                .Cursor = Cursors.Hand
            }
            btn.FlatAppearance.BorderSize = 0
            Return btn
        End Function

        ' =====================================================================
        ' 1. AKUISISI GAMBAR (Buka File & Drag-Drop)
        ' =====================================================================
        Private Sub OnBukaGambar(sender As Object, e As EventArgs)
            Using dlg As New OpenFileDialog()
                dlg.Title = "Pilih Gambar untuk Diproses di Privy"
                dlg.Filter = "File Gambar (*.jpg;*.jpeg;*.png;*.bmp)|*.jpg;*.jpeg;*.png;*.bmp"

                ' Arahkan default ke folder test-fixtures jika tersedia
                Dim fixtureDir As String = Path.GetFullPath(Path.Combine(Application.StartupPath, "..\..\.."))
                If File.Exists(Path.Combine(fixtureDir, "fixture-dirty-gps.jpg")) Then dlg.InitialDirectory = fixtureDir

                If dlg.ShowDialog() = DialogResult.OK Then
                    MuatGambar(dlg.FileName)
                End If
            End Using
        End Sub

        Private Sub OnFormDragEnter(sender As Object, e As DragEventArgs)
            If e.Data.GetDataPresent(DataFormats.FileDrop) Then
                e.Effect = DragDropEffects.Copy
            End If
        End Sub

        Private Sub OnFormDragDrop(sender As Object, e As DragEventArgs)
            Dim files As String() = CType(e.Data.GetData(DataFormats.FileDrop), String())
            If files IsNot Nothing AndAlso files.Length > 0 Then
                MuatGambar(files(0))
            End If
        End Sub

        Private Sub MuatGambar(pathFile As String)
            Try
                Dim bytes = File.ReadAllBytes(pathFile)
                Dim scan = MetadataEngine.PindaiDariBytes(bytes)
                If scan.FormatFile = "Tidak Dikenal" Then Throw New InvalidDataException("Pilih JPEG, PNG atau BMP.")
                Dim asli As Bitmap
                Using ms As New MemoryStream(bytes), tmp As New Bitmap(ms)
                    asli = MetadataEngine.BersihkanMetadata(tmp, 1)
                End Using
                _gambarAsli?.Dispose()
                _gambarAsli = asli
                _pathAsli = pathFile
                _ukuranAsliBytes = bytes.LongLength
                _scanTerakhir = scan
                _btnReset.Enabled = True
                OnReset(Me, EventArgs.Empty)
            Catch ex As Exception
                MessageBox.Show("Gagal membuka gambar: " & ex.Message, "Privy Error", MessageBoxButtons.OK, MessageBoxIcon.Error)
            End Try
        End Sub

        Private Sub TampilkanHasilScanMetadata(scan As HasilScanMetadata)
            _lvMetadata.Items.Clear()
            If scan Is Nothing OrElse scan.DaftarTag.Count = 0 Then
                _lblStatusMeta.Text = "✓ Bersih — 0 Tag Metadata Terdeteksi"
                _lblStatusMeta.ForeColor = Color.FromArgb(14, 124, 123)
            Else
                Dim infoGps As String = If(scan.AdaGPS, "⚠ GPS TERDETEKSI! ", "⚠ ")
                _lblStatusMeta.Text = $"{infoGps}{scan.DaftarTag.Count} Tag ({scan.JumlahSensitif} Sensitif)"
                _lblStatusMeta.ForeColor = Color.FromArgb(200, 16, 46)

                For Each item In scan.DaftarTag.OrderByDescending(Function(tag) tag.NamaTag.StartsWith("GPS "))
                    Dim lvi As New ListViewItem(item.NamaTag)
                    lvi.SubItems.Add(item.Nilai)
                    lvi.ToolTipText = item.NamaTag & "   " & item.Nilai
                    If item.Sensitif Then lvi.ForeColor = Color.FromArgb(185, 28, 28)
                    _lvMetadata.Items.Add(lvi)
                Next
            End If
        End Sub

        ' =====================================================================
        ' 2. PEMBERSIHAN METADATA EXIF + ORIENTATION FIX
        ' =====================================================================
        Private Sub OnBersihkanMetadata(sender As Object, e As EventArgs)
            If _gambarAktif Is Nothing Then Return
            SimpanStateUndo()

            Dim orientasi As Integer = If(_metadataSudahDibersihkan OrElse _scanTerakhir Is Nothing, 1, _scanTerakhir.OrientasiExif)
            Dim hasilBersih As Bitmap = MetadataEngine.BersihkanMetadata(_gambarAktif, orientasi)
            _gambarAktif.Dispose()
            _gambarAktif = hasilBersih
            _pbKanvas.Image = _gambarAktif
            _metadataSudahDibersihkan = True

            ' Perbarui status UI menjadi bersih (0 tag)
            TampilkanHasilScanMetadata(New HasilScanMetadata())
            PerbaruiInfoGambar()
            PerbaruiEstimasiKompresi()
        End Sub

        ' =====================================================================
        ' 3. SENSOR VISUAL (MOUSE DRAG -> MOSAIK / BLUR / BLACKOUT)
        ' =====================================================================
        Private Sub OnKanvasMouseDown(sender As Object, e As MouseEventArgs)
            If _gambarAktif Is Nothing OrElse e.Button <> MouseButtons.Left Then Return
            _sedangDrag = True
            _titikAwal = e.Location
            _kotakSeleksiLayar = New Rectangle(e.Location, Size.Empty)
        End Sub

        Private Sub OnKanvasMouseMove(sender As Object, e As MouseEventArgs)
            If Not _sedangDrag Then Return
            Dim x As Integer = Math.Min(_titikAwal.X, e.X)
            Dim y As Integer = Math.Min(_titikAwal.Y, e.Y)
            Dim w As Integer = Math.Abs(e.X - _titikAwal.X)
            Dim h As Integer = Math.Abs(e.Y - _titikAwal.Y)
            _kotakSeleksiLayar = New Rectangle(x, y, w, h)
            _pbKanvas.Invalidate()
        End Sub

        Private Sub OnKanvasMouseUp(sender As Object, e As MouseEventArgs)
            If Not _sedangDrag Then Return
            OnKanvasMouseMove(sender, e)
            _sedangDrag = False

            Dim areaGambar As Rectangle = KonversiLayarKeKoordinatGambar(_kotakSeleksiLayar)
            _kotakSeleksiLayar = Rectangle.Empty

            If areaGambar.Width > 0 AndAlso areaGambar.Height > 0 Then
                SimpanStateUndo()
                Dim mode As ModeRedaksi = ModeRedaksi.Mosaik
                If _rbBlur.Checked Then mode = ModeRedaksi.Blur
                If _rbBlackout.Checked Then mode = ModeRedaksi.Blackout

                RedaksiEngine.TerapkanSensor(_gambarAktif, areaGambar, mode, _tbIntensitas.Value)
                _pbKanvas.Image = _gambarAktif
                PerbaruiEstimasiKompresi()
            End If
            _pbKanvas.Invalidate()
        End Sub

        Private Sub OnKanvasPaint(sender As Object, e As PaintEventArgs)
            If _gambarAktif Is Nothing Then
                Dim tengah = TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter
                TextRenderer.DrawText(e.Graphics, "Seret gambar ke sini", Font, _pbKanvas.ClientRectangle, Color.White, tengah)
                Return
            End If
            If _sedangDrag AndAlso _kotakSeleksiLayar.Width > 0 AndAlso _kotakSeleksiLayar.Height > 0 Then
                Using pen As New Pen(Color.FromArgb(239, 68, 68), 2.0F)
                    pen.DashStyle = DashStyle.Dash
                    e.Graphics.DrawRectangle(pen, _kotakSeleksiLayar)
                End Using
                Using br As New SolidBrush(Color.FromArgb(45, 239, 68, 68))
                    e.Graphics.FillRectangle(br, _kotakSeleksiLayar)
                End Using
            End If
        End Sub

        ''' <summary>
        ''' Memetakan koordinat seleksi mouse pada PictureBox (SizeMode.Zoom)
        ''' ke koordinat piksel asli pada Bitmap.
        ''' </summary>
        Private Function KonversiLayarKeKoordinatGambar(rectLayar As Rectangle) As Rectangle
            If _gambarAktif Is Nothing Then Return Rectangle.Empty

            Dim w = _gambarAktif.Width, h = _gambarAktif.Height
            Dim kotak = _pbKanvas.ClientSize
            Dim rasio = Math.Min(kotak.Width / CSng(w), kotak.Height / CSng(h))
            Dim lebar = CInt(Math.Truncate(w * rasio)), tinggi = CInt(Math.Truncate(h * rasio))
            Dim tampil As New Rectangle((kotak.Width - lebar) \ 2, (kotak.Height - tinggi) \ 2, lebar, tinggi)
            Dim area = Rectangle.Intersect(tampil, rectLayar)
            If area.Width <= 0 OrElse area.Height <= 0 Then Return Rectangle.Empty
            ' Sertakan piksel yang hanya tertutup sebagian di tepi seleksi.
            Return Rectangle.FromLTRB(
                CInt(Math.Floor((area.Left - tampil.Left) * CDbl(w) / lebar)),
                CInt(Math.Floor((area.Top - tampil.Top) * CDbl(h) / tinggi)),
                CInt(Math.Ceiling((area.Right - tampil.Left) * CDbl(w) / lebar)),
                CInt(Math.Ceiling((area.Bottom - tampil.Top) * CDbl(h) / tinggi)))
        End Function

        ' =====================================================================
        ' 4. UNDO, RESET & KOMPRESI / SIMPAN
        ' =====================================================================
        Private Sub SimpanStateUndo()
            If _gambarAktif Is Nothing Then Return
            If _undoStack.Count >= 15 Then
                ' Batasi memori maksimal 15 langkah undo
                Dim arr = _undoStack.ToArray()
                _undoStack.Clear()
                For i As Integer = arr.Length - 2 To 0 Step -1
                    _undoStack.Push(arr(i))
                Next
                arr(arr.Length - 1).Gambar.Dispose()
            End If
            _undoStack.Push((CType(_gambarAktif.Clone(), Bitmap), _metadataSudahDibersihkan))
            _btnUndo.Enabled = True
        End Sub

        Private Sub BersihkanUndoStack()
            While _undoStack.Count > 0
                _undoStack.Pop().Gambar.Dispose()
            End While
        End Sub

        Private Sub OnUndo(sender As Object, e As EventArgs)
            If _undoStack.Count = 0 Then Return
            _gambarAktif?.Dispose()
            Dim sebelumnya = _undoStack.Pop()
            _gambarAktif = sebelumnya.Gambar
            _metadataSudahDibersihkan = sebelumnya.Bersih
            TampilkanHasilScanMetadata(If(sebelumnya.Bersih, New HasilScanMetadata(), _scanTerakhir))
            _pbKanvas.Image = _gambarAktif
            _btnUndo.Enabled = (_undoStack.Count > 0)
            PerbaruiInfoGambar()
            PerbaruiEstimasiKompresi()
        End Sub

        Private Sub OnReset(sender As Object, e As EventArgs)
            If _gambarAsli Is Nothing Then Return
            BersihkanUndoStack()
            _gambarAktif?.Dispose()
            _gambarAktif = CType(_gambarAsli.Clone(), Bitmap)
            _pbKanvas.Image = _gambarAktif
            _metadataSudahDibersihkan = False
            _btnUndo.Enabled = False
            TampilkanHasilScanMetadata(_scanTerakhir)
            PerbaruiInfoGambar()
            PerbaruiEstimasiKompresi()
        End Sub

        Private Sub PerbaruiInfoGambar()
            If _gambarAktif Is Nothing Then Return
            Dim nama As String = Path.GetFileName(_pathAsli)
            _btnBersihkanMeta.Enabled = Not _metadataSudahDibersihkan AndAlso _scanTerakhir.DaftarTag.Count > 0
            _lblInfoGambar.Text = $"{_gambarAktif.Width} × {_gambarAktif.Height} px    •    Tarik kotak untuk menyensor    •    {nama}"
        End Sub

        Private Sub PerbaruiEstimasiKompresi()
            Dim jpeg = _cbFormat.SelectedIndex = 0
            _tbQuality.Enabled = jpeg
            _lblQuality.Text = If(jpeg, $"Kualitas JPEG   {_tbQuality.Value}%", "PNG tanpa pengaturan kualitas")
            If _gambarAktif Is Nothing Then Return
            Dim fmt = If(jpeg, "JPEG", "PNG")
            _btnSimpan.Enabled = False
            _hasil = Nothing
            Try
                If Not _metadataSudahDibersihkan AndAlso _scanTerakhir.OrientasiExif <> 1 Then
                    Using tegak = MetadataEngine.BersihkanMetadata(_gambarAktif, _scanTerakhir.OrientasiExif)
                        _hasil = KompresiEngine.KompresDanVerifikasi(tegak, fmt, _tbQuality.Value, _ukuranAsliBytes)
                    End Using
                Else
                    _hasil = KompresiEngine.KompresDanVerifikasi(_gambarAktif, fmt, _tbQuality.Value, _ukuranAsliBytes)
                End If
                Dim p = _hasil.PersenHemat
                Dim perubahan = If(p >= 0, $"Hemat {p:F1}%", $"Lebih besar {-p:F1}%")
                _lblEstimasiUkuran.Text = $"Asli {FormatUkuranFile(_ukuranAsliBytes)}   →   Hasil {FormatUkuranFile(_hasil.UkuranHasilBytes)}" &
                    vbCrLf & $"{perubahan}   •   {_hasil.SisaTagMetadata} tag pada hasil"
                _btnSimpan.Enabled = _hasil.SisaTagMetadata = 0
            Catch ex As Exception
                _lblEstimasiUkuran.Text = "Gagal menyiapkan hasil ekspor."
            End Try
        End Sub

        Private Sub OnSimpanHasil(sender As Object, e As EventArgs)
            If _gambarAktif Is Nothing Then Return
            Dim isJpeg As Boolean = (_cbFormat.SelectedIndex = 0)
            If _hasil Is Nothing Then Return

            Using dlg As New SaveFileDialog()
                dlg.Title = "Simpan Hasil Gambar Bersih (Privy)"
                dlg.Filter = If(isJpeg, "JPEG Image (*.jpg)|*.jpg", "PNG Image (*.png)|*.png")
                dlg.FileName = Path.GetFileNameWithoutExtension(_pathAsli) & "_privy_clean" & If(isJpeg, ".jpg", ".png")

                If dlg.ShowDialog() = DialogResult.OK Then
                    Try
                        Dim sisa = MetadataEngine.PindaiDariBytes(_hasil.BytesHasil).DaftarTag.Count
                        If sisa <> 0 Then Throw New InvalidDataException("Metadata masih terdeteksi.")
                        File.WriteAllBytes(dlg.FileName, _hasil.BytesHasil)
                        MessageBox.Show("Gambar tersimpan." & vbCrLf & _lblEstimasiUkuran.Text, "PRIVY — Verifikasi ekspor")
                    Catch ex As Exception
                        MessageBox.Show("Gagal menyimpan gambar. " & ex.Message, "PRIVY")
                    End Try
                End If
            End Using
        End Sub

        Protected Overrides Sub Dispose(disposing As Boolean)
            If disposing Then
                BersihkanUndoStack()
                _gambarAktif?.Dispose()
                _gambarAsli?.Dispose()
            End If
            MyBase.Dispose(disposing)
        End Sub
    End Class
End Namespace
