using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace Proyectapp;

/// Presentaciones: PDF directamente; PowerPoint, Keynote y OpenDocument se convierten antes a PDF
/// con lo que haya en el ordenador (Keynote o PowerPoint en Mac, PowerPoint en Windows, o LibreOffice).
/// Cada diapositiva se dibuja con PDFium, el motor de PDF de Chrome.
public static class Presentaciones
{
    public static readonly string[] Pdf = { "pdf" };
    public static readonly string[] Diapositivas = { "pptx", "ppt", "pps", "ppsx", "key", "odp" };

    public static bool EsPresentacion(string ruta)
    {
        var ext = Formatos.Extension(ruta);
        return Pdf.Contains(ext) || Diapositivas.Contains(ext);
    }

    public static bool NecesitaConversion(string ruta) => Diapositivas.Contains(Formatos.Extension(ruta));

    // =====================================================================
    // PDFium
    // =====================================================================

    private const string Biblioteca = "pdfium";
    [DllImport(Biblioteca)] private static extern void FPDF_InitLibrary();
    [DllImport(Biblioteca)] private static extern IntPtr FPDF_LoadDocument([MarshalAs(UnmanagedType.LPUTF8Str)] string ruta, IntPtr clave);
    [DllImport(Biblioteca)] private static extern void FPDF_CloseDocument(IntPtr documento);
    [DllImport(Biblioteca)] private static extern uint FPDF_GetLastError();
    [DllImport(Biblioteca)] private static extern int FPDF_GetPageCount(IntPtr documento);
    [DllImport(Biblioteca)] private static extern IntPtr FPDF_LoadPage(IntPtr documento, int indice);
    [DllImport(Biblioteca)] private static extern void FPDF_ClosePage(IntPtr pagina);
    [DllImport(Biblioteca)] private static extern float FPDF_GetPageWidthF(IntPtr pagina);
    [DllImport(Biblioteca)] private static extern float FPDF_GetPageHeightF(IntPtr pagina);
    [DllImport(Biblioteca)] private static extern IntPtr FPDFBitmap_Create(int ancho, int alto, int alfa);
    [DllImport(Biblioteca)] private static extern void FPDFBitmap_FillRect(IntPtr mapa, int x, int y, int ancho, int alto, uint color);
    [DllImport(Biblioteca)] private static extern IntPtr FPDFBitmap_GetBuffer(IntPtr mapa);
    [DllImport(Biblioteca)] private static extern int FPDFBitmap_GetStride(IntPtr mapa);
    [DllImport(Biblioteca)] private static extern void FPDFBitmap_Destroy(IntPtr mapa);
    [DllImport(Biblioteca)] private static extern void FPDF_RenderPageBitmap(IntPtr mapa, IntPtr pagina, int x, int y, int ancho, int alto, int giro, int opciones);

    // PDFium no se puede usar desde dos hilos a la vez.
    private static readonly object Cerrojo = new();
    private static bool iniciado;
    private static readonly Dictionary<string, IntPtr> Abiertos = new();

    private const int ConAnotaciones = 0x01;
    private const int ParaImprimirNo = 0x00;

    private static IntPtr Documento(string pdf)
    {
        if (!iniciado)
        {
            FPDF_InitLibrary();
            iniciado = true;
        }
        if (Abiertos.TryGetValue(pdf, out var abierto)) return abierto;
        var documento = FPDF_LoadDocument(pdf, IntPtr.Zero);
        if (documento == IntPtr.Zero)
        {
            var error = FPDF_GetLastError();
            throw new InvalidOperationException(error switch
            {
                2 => "no se encuentra el archivo",
                3 => "el archivo no es un PDF válido o está dañado",
                4 => "el PDF tiene contraseña",
                _ => $"PDFium no pudo abrirlo (error {error})",
            });
        }
        Abiertos[pdf] = documento;
        return documento;
    }

    /// Número de páginas (diapositivas) del PDF.
    public static int Paginas(string pdf)
    {
        lock (Cerrojo) return FPDF_GetPageCount(Documento(pdf));
    }

    /// Dibuja una página para que quepa en `maxAncho` × `maxAlto` píxeles, sobre blanco como el papel.
    public static Bitmap Dibujar(string pdf, int indice, int maxAncho, int maxAlto)
    {
        lock (Cerrojo)
        {
            var documento = Documento(pdf);
            var pagina = FPDF_LoadPage(documento, indice);
            if (pagina == IntPtr.Zero) throw new InvalidOperationException($"no se pudo leer la página {indice + 1}");
            try
            {
                double w = Math.Max(1, FPDF_GetPageWidthF(pagina)), h = Math.Max(1, FPDF_GetPageHeightF(pagina));
                var escala = Math.Min(maxAncho / w, maxAlto / h);
                var ancho = Math.Max(1, (int)Math.Round(w * escala));
                var alto = Math.Max(1, (int)Math.Round(h * escala));
                var mapa = FPDFBitmap_Create(ancho, alto, 0);
                if (mapa == IntPtr.Zero) throw new InvalidOperationException("sin memoria para dibujar la diapositiva");
                try
                {
                    FPDFBitmap_FillRect(mapa, 0, 0, ancho, alto, 0xFFFFFFFF);
                    FPDF_RenderPageBitmap(mapa, pagina, 0, 0, ancho, alto, 0, ConAnotaciones | ParaImprimirNo);
                    var origen = FPDFBitmap_GetBuffer(mapa);
                    var paso = FPDFBitmap_GetStride(mapa);
                    var destino = new WriteableBitmap(new PixelSize(ancho, alto), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Opaque);
                    using (var marco = destino.Lock())
                    {
                        var fila = new byte[ancho * 4];
                        for (var y = 0; y < alto; y++)
                        {
                            Marshal.Copy(origen + y * paso, fila, 0, fila.Length);
                            // PDFium entrega BGRx: el cuarto byte no es alfa fiable.
                            for (var x = 3; x < fila.Length; x += 4) fila[x] = 255;
                            Marshal.Copy(fila, 0, marco.Address + y * marco.RowBytes, fila.Length);
                        }
                    }
                    return destino;
                }
                finally
                {
                    FPDFBitmap_Destroy(mapa);
                }
            }
            finally
            {
                FPDF_ClosePage(pagina);
            }
        }
    }

    /// Cierra un PDF abierto (al quitarlo de la lista o reemplazarlo).
    public static void Cerrar(string pdf)
    {
        lock (Cerrojo)
        {
            if (Abiertos.Remove(pdf, out var documento)) FPDF_CloseDocument(documento);
        }
    }

    // =====================================================================
    // Conversión de PowerPoint, Keynote u OpenDocument a PDF
    // =====================================================================

    private static readonly string Carpeta = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Proyectapp", "Presentaciones");

    /// PDF ya convertido de esta versión del archivo, si existe.
    public static string? Convertido(string ruta)
    {
        var destino = DestinoDe(ruta);
        return destino != null && File.Exists(destino) ? destino : null;
    }

    /// PDF que se usa para proyectar: el propio archivo si es PDF, o el convertido.
    public static string? PdfDe(string ruta) => NecesitaConversion(ruta) ? Convertido(ruta) : ruta;

    private static string? DestinoDe(string ruta)
    {
        try
        {
            var info = new FileInfo(ruta);
            if (!info.Exists) return null;
            var firma = Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes($"{info.FullName}|{info.Length}|{info.LastWriteTimeUtc.Ticks}")))[..16];
            return Path.Combine(Carpeta, firma + ".pdf");
        }
        catch
        {
            return null;
        }
    }

    /// Convierte a PDF con el primer programa que funcione. Devuelve la ruta del PDF y con qué se hizo.
    public static async Task<(string Pdf, string Programa)> Convertir(string ruta)
    {
        var destino = DestinoDe(ruta) ?? throw new InvalidOperationException("no se encuentra el archivo");
        if (File.Exists(destino)) return (destino, "antes");
        Directory.CreateDirectory(Carpeta);
        var temporal = Path.Combine(Carpeta, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temporal);
        var errores = new List<string>();
        try
        {
            foreach (var (nombre, intento) in Programas(ruta, temporal))
            {
                try
                {
                    var hecho = await intento();
                    if (hecho != null && File.Exists(hecho) && new FileInfo(hecho).Length > 0)
                    {
                        File.Move(hecho, destino, overwrite: true);
                        return (destino, nombre);
                    }
                    errores.Add(nombre + ": no produjo el PDF");
                }
                catch (Exception ex)
                {
                    errores.Add(nombre + ": " + ex.Message);
                }
            }
        }
        finally
        {
            try { Directory.Delete(temporal, recursive: true); } catch { /* temporal */ }
        }
        throw new InvalidOperationException(errores.Count == 0
            ? "no hay en este ordenador ningún programa para convertirla"
            : "no se pudo convertir (" + string.Join("; ", errores) + ")");
    }

    private static IEnumerable<(string, Func<Task<string?>>)> Programas(string ruta, string carpeta)
    {
        var salida = Path.Combine(carpeta, Path.GetFileNameWithoutExtension(ruta) + ".pdf");
        var ext = Formatos.Extension(ruta);
        if (OperatingSystem.IsMacOS())
        {
            if (Directory.Exists("/Applications/Keynote.app"))
            {
                yield return ("Keynote", () => AppleScript($$"""
                    with timeout of 240 seconds
                      tell application "Keynote"
                        set documento to open (POSIX file {{Cita(ruta)}})
                        export documento to (POSIX file {{Cita(salida)}}) as PDF
                        close documento saving no
                      end tell
                    end timeout
                    """, salida));
            }
            if (ext != "key" && Directory.Exists("/Applications/Microsoft PowerPoint.app"))
            {
                yield return ("PowerPoint", () => AppleScript($$"""
                    with timeout of 240 seconds
                      tell application "Microsoft PowerPoint"
                        open (POSIX file {{Cita(ruta)}})
                        set documento to active presentation
                        save documento in (POSIX file {{Cita(salida)}}) as save as PDF
                        close documento saving no
                      end tell
                    end timeout
                    """, salida));
            }
        }
        if (OperatingSystem.IsWindows() && ext != "key")
        {
            yield return ("PowerPoint", () => PowerPointWindows(ruta, salida));
        }
        if (ext != "key" && LibreOffice() is { } soffice)
        {
            yield return ("LibreOffice", () => ConLibreOffice(soffice, ruta, carpeta));
        }
    }

    private static string Cita(string texto) => "\"" + texto.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";

    private static async Task<string?> AppleScript(string guion, string salida)
    {
        var (codigo, error) = await Ejecutar("/usr/bin/osascript", new[] { "-e", guion }, TimeSpan.FromSeconds(260));
        if (codigo != 0) throw new InvalidOperationException(Breve(error));
        return salida;
    }

    private static async Task<string?> PowerPointWindows(string ruta, string salida)
    {
        // Sin ventana visible; si PowerPoint no estaba abierto, se cierra al terminar.
        static string Ps(string v) => "'" + v.Replace("'", "''") + "'";
        var guion = $$"""
            $ErrorActionPreference = 'Stop'
            $pp = New-Object -ComObject PowerPoint.Application
            $antes = $pp.Presentations.Count
            $p = $pp.Presentations.Open({{Ps(ruta)}}, -1, 0, 0)
            $p.SaveAs({{Ps(salida)}}, 32)
            $p.Close()
            if ($antes -eq 0) { $pp.Quit() }
            """;
        var codificado = Convert.ToBase64String(Encoding.Unicode.GetBytes(guion));
        var (codigo, error) = await Ejecutar("powershell.exe", new[] { "-NoProfile", "-NonInteractive", "-EncodedCommand", codificado }, TimeSpan.FromSeconds(240));
        if (codigo != 0) throw new InvalidOperationException(error.Contains("80040154", StringComparison.Ordinal) || error.Contains("ComObject", StringComparison.Ordinal) ? "PowerPoint no está instalado" : Breve(error));
        return salida;
    }

    private static string? LibreOffice()
    {
        var candidatos = new List<string>();
        if (OperatingSystem.IsMacOS()) candidatos.Add("/Applications/LibreOffice.app/Contents/MacOS/soffice");
        if (OperatingSystem.IsWindows())
        {
            foreach (var raiz in new[] { Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86) })
            {
                if (!string.IsNullOrEmpty(raiz)) candidatos.Add(Path.Combine(raiz, "LibreOffice", "program", "soffice.exe"));
            }
        }
        if (OperatingSystem.IsLinux()) candidatos.AddRange(new[] { "/usr/bin/soffice", "/usr/bin/libreoffice", "/usr/local/bin/soffice" });
        return candidatos.FirstOrDefault(File.Exists);
    }

    private static async Task<string?> ConLibreOffice(string soffice, string ruta, string carpeta)
    {
        // Perfil propio: así funciona aunque LibreOffice esté abierto.
        var perfil = new Uri(Path.Combine(carpeta, "perfil")).AbsoluteUri;
        var (codigo, error) = await Ejecutar(soffice,
            new[] { "-env:UserInstallation=" + perfil, "--headless", "--norestore", "--convert-to", "pdf", "--outdir", carpeta, ruta },
            TimeSpan.FromSeconds(240));
        var hecho = Directory.GetFiles(carpeta, "*.pdf").FirstOrDefault();
        if (hecho == null) throw new InvalidOperationException(codigo == 0 ? "no produjo el PDF" : Breve(error));
        return hecho;
    }

    private static string Breve(string texto)
    {
        var limpio = string.Join(' ', texto.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        return limpio.Length == 0 ? "falló" : limpio.Length > 160 ? limpio[..160] + "…" : limpio;
    }

    private static async Task<(int Codigo, string Error)> Ejecutar(string programa, IEnumerable<string> argumentos, TimeSpan limite)
    {
        var inicio = new ProcessStartInfo(programa)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
        };
        foreach (var a in argumentos) inicio.ArgumentList.Add(a);
        using var proceso = Process.Start(inicio) ?? throw new InvalidOperationException("no arrancó");
        var error = proceso.StandardError.ReadToEndAsync();
        _ = proceso.StandardOutput.ReadToEndAsync();
        using var plazo = new CancellationTokenSource(limite);
        try
        {
            await proceso.WaitForExitAsync(plazo.Token);
        }
        catch (OperationCanceledException)
        {
            try { proceso.Kill(entireProcessTree: true); } catch { /* ya cerrado */ }
            throw new InvalidOperationException("tardó demasiado");
        }
        return (proceso.ExitCode, await error);
    }
}
