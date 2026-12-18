using Avalonia.Threading;

namespace Proyectapp;

/// Autoprueba para la compilación automática: carga una carpeta, proyecta y deja un informe.
/// Solo se activa con el argumento --autoprueba y las variables PROYECTAPP_PRUEBA y PROYECTAPP_INFORME.
/// Las líneas «CAPTURA nombre» piden al script una captura de pantalla en ese momento.
public static class Pruebas
{
    public static bool Activa(string[] argumentos) =>
        argumentos.Contains("--autoprueba")
        && !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("PROYECTAPP_PRUEBA"))
        && !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("PROYECTAPP_INFORME"));

    public static void ArrancarSiProcede(Motor motor, VentanaControl ventana, string[] argumentos)
    {
        if (!Activa(argumentos)) return;
        var carpeta = Environment.GetEnvironmentVariable("PROYECTAPP_PRUEBA")!;
        var informe = Environment.GetEnvironmentVariable("PROYECTAPP_INFORME")!;
        Dispatcher.UIThread.Post(async () =>
        {
            var lineas = new List<string>();
            void Escribir(string linea)
            {
                lineas.Add(linea);
                try { File.WriteAllLines(informe, lineas); } catch { /* se reintenta en la siguiente línea */ }
            }
            void Anotar(bool correcto, string texto) => Escribir((correcto ? "OK    " : "FALLO ") + texto);
            async Task Capturar(string nombre)
            {
                Escribir("CAPTURA " + nombre);
                await Task.Delay(2200);
            }
            async Task<bool> Hasta(Func<bool> condicion, double segundos)
            {
                for (var i = 0; i < segundos * 5 && !condicion(); i++) await Task.Delay(200);
                return condicion();
            }
            long Ms() => motor.Reproductor?.Time ?? -1;

            try
            {
                await Task.Delay(1500);
                Anotar(motor.ErrorDeMotor == null, "motor VLC cargado" + (motor.ErrorDeMotor == null ? "" : ": " + motor.ErrorDeMotor));
                Anotar(true, $"salidas de sonido: {motor.Dispositivos.Count} · atajos globales: {Plataforma.AtajosRegistrados}");

                var todos = Directory.GetFiles(carpeta);
                var audios = todos.Where(a => Formatos.Audio.Contains(Formatos.Extension(a))).ToList();
                var medios = todos.Where(a => Formatos.TipoDeArchivo(a) != null).ToList();
                var agregadas = motor.Agregar(medios);
                Anotar(agregadas >= 2, $"lista: {agregadas} piezas de {medios.Count} archivos");
                var video = motor.Piezas.FirstOrDefault(p => p.Tipo == TipoPieza.Video);
                var imagen = motor.Piezas.FirstOrDefault(p => p.Tipo == TipoPieza.Imagen);
                if (video == null || imagen == null)
                {
                    Anotar(false, "faltan un vídeo y una imagen en la carpeta de prueba");
                    return;
                }
                Anotar(await Hasta(() => video.Duracion is > 1, 8), $"duración detectada del {Formatos.Extension(video.Ruta)}: {video.Duracion} s");
                Anotar(video.Subtitulos != null, "subtítulos .srt asociados solos: " + Path.GetFileName(video.Subtitulos ?? "ninguno"));
                Anotar(await Hasta(() => motor.MiniaturasDeLista.Count >= 2, 15), $"miniaturas de la lista: {motor.MiniaturasDeLista.Count}");
                var previaVideo = await motor.PreviaDe(video);
                Anotar(previaVideo.Fotogramas.Count >= 3 && previaVideo.Detalle.Contains("640"),
                    $"previsualización: {previaVideo.Fotogramas.Count} fotogramas · {previaVideo.Detalle}");

                motor.Comprobar(avisar: true);
                await Hasta(() => !motor.Comprobando, 10);
                Anotar(!motor.Comprobando && !motor.Problemas.Values.Any(p => p.Grave) && motor.Faltantes.Count == 0,
                    "comprobación: " + (motor.Nota ?? motor.Aviso ?? "sin resultado"));

                // Orden de la lista: lo mismo que hace el arrastre con el ratón
                var cabeza = motor.Piezas[0];
                motor.MoverA(cabeza, motor.Piezas.Count - 1);
                var alFinal = motor.Piezas[^1] == cabeza;
                motor.MoverA(cabeza, 0);
                Anotar(alFinal && motor.Piezas[0] == cabeza, "mover una pieza a otro puesto de la lista y devolverla");

                // Color de fondo entre vídeos
                motor.FijarColorFondo("#1f4e79");
                Anotar(motor.Funcion.ColorFondo == "#1F4E79" && Formatos.ColorValido("rojo") == null
                       && Funcion.DeJson(motor.Funcion.AJson()).ColorFondo == "#1F4E79",
                    "color de fondo elegido, validado y guardado en la función");

                // Vídeo: la salida se abre sola
                motor.Lanzar(video);
                Anotar(await Hasta(() => motor.EsVideo && motor.Tiempo > 1.5, 10) && motor.Reproduciendo,
                    $"vídeo en marcha: {motor.Tiempo:0.0} de {motor.Duracion:0.0} s");
                Anotar(ventana.SalidaAbierta, $"la salida se abre sola al lanzar (en proyector: {ventana.SalidaEnProyector})");
                Escribir((await Hasta(() => motor.Previa != null, 5) ? "OK    " : "AVISO ") + "miniatura en vivo de lo que ve el público");
                await Capturar("1-video");

                // Negro
                motor.AlternarNegro();
                await Task.Delay(900);
                var congelado = Ms();
                await Task.Delay(900);
                Anotar(motor.Negro && !motor.Reproduciendo && Ms() == congelado, $"negro: vídeo detenido en {congelado} ms");
                motor.AlternarNegro();
                await Task.Delay(1200);
                Anotar(!motor.Negro && motor.Reproduciendo && Ms() > congelado, $"al quitar negro continúa: {Ms()} ms");

                // Lista y volumen propio
                motor.Mover(video, 1);
                Anotar(motor.EsVideo && motor.Reproduciendo && motor.Piezas.IndexOf(video) == 1, "reordenar la lista no interrumpe la proyección");
                motor.FijarVolumen(0.5);
                Anotar(video.Volumen == 0.5 && motor.Funcion.Volumen == 1, "el volumen cambiado durante el vídeo se guarda en ese vídeo");

                // Mensaje que corta el vídeo: el punto queda guardado
                await Hasta(() => motor.Tiempo > 6.5, 10);
                var corte = motor.Tiempo;
                motor.MostrarMensaje("Empezamos en 10 minutos");
                Anotar(motor.EsImagen && motor.EsMensaje && motor.ImagenVisible != null, "mensaje rápido en pantalla");
                Anotar(video.Posicion is { } guardado && Math.Abs(guardado - corte) < 2, $"punto del corte guardado: {video.Posicion:0.0} (cortado en {corte:0.0})");
                await Capturar("2-mensaje");

                // Cuenta atrás
                motor.IniciarCuenta(90, "");
                var primera = motor.ImagenVisible;
                await Task.Delay(1700);
                Anotar(motor.EsMensaje && motor.TituloEnPantalla.StartsWith("Cuenta atrás") && !ReferenceEquals(primera, motor.ImagenVisible),
                    "cuenta atrás en pantalla y avanzando");

                // Música de espera
                if (audios.Count > 0)
                {
                    motor.FijarMusica(audios);
                    motor.EncenderMusica();
                    Anotar(await Hasta(() => motor.MusicaSonando, 6) && motor.MusicaEncendida, $"música de espera sonando: «{motor.PistaMusica}»");
                }
                else
                {
                    Anotar(false, "falta el audio de prueba");
                }

                // Seguir donde se cortó: la música se calla
                var punto = video.Posicion ?? 0;
                motor.Lanzar(video, video.Posicion);
                Anotar(await Hasta(() => motor.EsVideo && motor.Tiempo >= punto + 0.5, 10) && motor.Tiempo < punto + 6,
                    $"el vídeo sigue desde el corte: {motor.Tiempo:0.0} (guardado {punto:0.0})");
                Anotar(await Hasta(() => !motor.MusicaSonando, 5) && motor.MusicaEncendida, "la música se calla durante el vídeo");

                // Final natural: fondo, punto olvidado y música de vuelta
                Anotar(await Hasta(() => !motor.EsVideo, 20) && motor.Contenido == Contenido.Fondo, "al terminar el vídeo vuelve al fondo");
                Anotar(video.Posicion == null && video.Pasada, "al terminar entero se olvida el punto y queda como ya pasado");
                Anotar(await Hasta(() => motor.MusicaSonando, 6), "la música vuelve sola al terminar el vídeo");
                motor.ApagarMusica();
                Anotar(await Hasta(() => !motor.MusicaSonando, 6) && !motor.MusicaEncendida, "la música se apaga al pararla");

                // Imagen fija y mini control
                motor.Lanzar(imagen);
                Anotar(await Hasta(() => motor.EsImagen && !motor.EsMensaje && motor.ImagenVisible != null, 5), "imagen en pantalla");
                ventana.MostrarMini();
                await Task.Delay(400);
                Anotar(ventana.MiniVisible, "mini control flotante visible");
                await Capturar("3-imagen");
                ventana.OcultarMini();
                motor.VolverAlFondo();
                Anotar(motor.Contenido == Contenido.Fondo, "volver al fondo retira la imagen");

                // Encuadre: cálculo del recorte (vídeo 1920×1080 con bandas del 12 % arriba y abajo, pantalla 16:9)
                var bandasDePrueba = new Bandas { Arriba = 0.12, Abajo = 0.12 };
                var llenar = Encuadres.Recorte(1920, 1080, 1, 16.0 / 9, Encuadre.Llenar, bandasDePrueba, new Ajuste());
                var sinBandas = Encuadres.Recorte(1920, 1080, 1, 16.0 / 9, Encuadre.SinBandas, bandasDePrueba, new Ajuste());
                var completa = Encuadres.Recorte(1920, 1080, 1, 16.0 / 9, Encuadre.Completa, bandasDePrueba, new Ajuste());
                Anotar(llenar is { Ancho: >= 1455 and <= 1463, Alto: >= 819 and <= 823 } && sinBandas is { Ancho: 1920, Alto: >= 819 and <= 823 } && completa == null
                       && Encuadres.Geometria(sinBandas, 1920, 1080) == "0+130+0+129",
                    $"cálculo del encuadre: llenar {Encuadres.Geometria(llenar, 1920, 1080)} · sin bandas {Encuadres.Geometria(sinBandas, 1920, 1080)} · completa entera");

                // Vídeo con bandas negras dentro del archivo
                var panoramica = motor.Piezas.FirstOrDefault(p => p.Tipo == TipoPieza.Video && p.Ruta.Contains("panoramica"));
                if (panoramica == null)
                {
                    Anotar(false, "falta el vídeo panorámico de prueba");
                }
                else
                {
                    motor.PedirFotogramas(panoramica);
                    Anotar(await Hasta(() => !motor.SacandoFotogramas.Contains(panoramica.Id), 60) && motor.Fotogramas.GetValueOrDefault(panoramica.Id)?.Count >= 6,
                        $"fotogramas para la tira de la lista: {motor.Fotogramas.GetValueOrDefault(panoramica.Id)?.Count ?? 0}");
                    var franja = panoramica.Bandas;
                    Anotar(franja != null && Math.Abs(franja.Arriba - 0.128) < 0.03 && Math.Abs(franja.Abajo - 0.128) < 0.03 && franja.Izquierda + franja.Derecha < 0.02,
                        "bandas del archivo detectadas: " + (franja?.Texto ?? "ninguna"));
                    motor.FijarEncuadreGeneral(Encuadre.SinBandas);
                    motor.Lanzar(panoramica);
                    Anotar(await Hasta(() => motor.EsVideo && motor.Tiempo > 1 && motor.RecorteActual != null, 10),
                        $"vídeo sin sus bandas: recorte {motor.RecorteActual ?? "ninguno"}");
                    await Capturar("5-sin-bandas");
                    motor.FijarEncuadreGeneral(Encuadre.Llenar);
                    motor.CambiarAjuste(a => a.Zoom = 1.4);
                    motor.CambiarAjuste(a => a.X = 1);
                    await Task.Delay(500);
                    Anotar(motor.RecorteActual is { } r && r != Encuadres.Geometria(Encuadres.Recorte(640, 360, 1, 16.0 / 9, Encuadre.SinBandas, franja, new Ajuste()), 640, 360),
                        $"llenar, ampliar y mover en vivo: recorte {motor.RecorteActual}");
                    await Capturar("6-llenar-zoom");
                    motor.VolverAlFondo();
                    motor.RestablecerAjuste();
                    motor.FijarEncuadreGeneral(Encuadre.Completa);
                }

                // Presentación en PDF: diapositivas, avance, final y volver donde se quedó
                var presentacion = motor.Piezas.FirstOrDefault(p => p.Tipo == TipoPieza.Presentacion);
                if (presentacion == null)
                {
                    Anotar(false, "falta la presentación PDF de prueba");
                }
                else
                {
                    motor.Lanzar(presentacion);
                    Anotar(await Hasta(() => motor.EnPresentacion && motor.TotalDiapositivas == 4, 10),
                        $"presentación en pantalla: {motor.Diapositiva + 1} de {motor.TotalDiapositivas}");
                    await Capturar("presentacion-1");
                    motor.SiguienteDiapositiva();
                    await Hasta(() => motor.Diapositiva == 1, 5);
                    motor.SiguienteDiapositiva();
                    await Hasta(() => motor.Diapositiva == 2, 5);
                    Anotar(motor.Diapositiva == 2 && presentacion.Posicion == 2, "pasar diapositivas y recordar por dónde va");
                    motor.AnteriorDiapositiva();
                    Anotar(await Hasta(() => motor.Diapositiva == 1, 5), "volver a la anterior");
                    motor.IrADiapositiva(3);
                    await Hasta(() => motor.Diapositiva == 3, 5);
                    motor.SiguienteDiapositiva();
                    await Task.Delay(300);
                    Anotar(motor.Diapositiva == 3 && motor.EnPresentacion && motor.Aviso?.Contains("última") == true, "en la última diapositiva avisa y no se sale");
                    await Capturar("presentacion-4");
                    ventana.CerrarSalida();
                    await Task.Delay(800);
                    await Capturar("presentacion-control");
                    motor.AlternarNegro();
                    var negroPresentacion = motor.Negro;
                    motor.AlternarNegro();
                    Anotar(negroPresentacion && !motor.Negro && motor.EnPresentacion && motor.Diapositiva == 3, "negro sobre la presentación y vuelta");
                    motor.VolverAlFondo();
                    motor.Lanzar(presentacion, presentacion.Posicion);
                    Anotar(await Hasta(() => motor.EnPresentacion && motor.Diapositiva == 3, 5), "al relanzarla sigue en la diapositiva donde se quedó");
                    motor.OlvidarPosicion(presentacion);
                    motor.VolverAlFondo();
                    motor.PedirFotogramas(presentacion);
                    Anotar(await Hasta(() => !motor.SacandoFotogramas.Contains(presentacion.Id) && motor.Fotogramas.GetValueOrDefault(presentacion.Id)?.Count == 4, 20),
                        $"miniaturas de las diapositivas: {motor.Fotogramas.GetValueOrDefault(presentacion.Id)?.Count ?? 0}");
                }

                // PowerPoint: se convierte a PDF si hay Keynote, PowerPoint o LibreOffice
                var pptx = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(carpeta).TrimEnd(Path.DirectorySeparatorChar))!, "extra", "05-diapositivas.pptx");
                if (File.Exists(pptx))
                {
                    motor.Agregar(new[] { pptx });
                    var powerpoint = motor.Piezas.LastOrDefault(p => p.Ruta == pptx);
                    if (powerpoint != null)
                    {
                        await Hasta(() => !motor.Convirtiendo.Contains(powerpoint.Id) && motor.Problemas.GetValueOrDefault(powerpoint.Id)?.Texto != "Convirtiendo a PDF…", 200);
                        var convertido = Presentaciones.PdfDe(powerpoint.Ruta);
                        Escribir((convertido != null ? "OK    " : "AVISO ") + "PowerPoint convertido a PDF: "
                                 + (convertido != null ? $"{Presentaciones.Paginas(convertido)} diapositivas · {motor.Nota}" : motor.Aviso ?? "sin programa para convertir"));
                        if (convertido != null)
                        {
                            motor.Lanzar(powerpoint);
                            Anotar(await Hasta(() => motor.EnPresentacion && motor.TotalDiapositivas == 3, 10), "PowerPoint en pantalla");
                            await Capturar("powerpoint");
                            motor.VolverAlFondo();
                        }
                        motor.Quitar(powerpoint);
                    }
                }

                // Imagen de prueba y márgenes
                motor.CambiarAjuste(a =>
                {
                    a.MargenIzquierda = 0.1;
                    a.MargenAbajo = 0.15;
                });
                motor.AlternarPrueba();
                Anotar(motor.Prueba && Math.Abs(motor.Funcion.Ajuste.MargenIzquierda - 0.1) < 0.001, "imagen de prueba en pantalla, con márgenes");
                await Capturar("7-prueba-margenes");
                motor.AlternarPrueba();
                motor.RestablecerAjuste();
                Anotar(!motor.Prueba && !motor.Funcion.Ajuste.HayMargenes, "imagen de prueba retirada y ajuste restablecido");

                // Mensaje guardado, recorte y encadenado
                motor.AgregarMensaje("Conversatorio con el equipo");
                var mensaje = motor.Piezas.LastOrDefault();
                Anotar(mensaje?.Tipo == TipoPieza.Texto, "mensaje añadido a la lista");
                if (mensaje != null)
                {
                    motor.MoverA(mensaje, motor.Piezas.IndexOf(video) + 1);
                    Anotar(motor.Piezas.IndexOf(mensaje) == motor.Piezas.IndexOf(video) + 1, "el mensaje queda justo detrás del vídeo");
                    motor.Lanzar(video);
                    await Hasta(() => motor.EsVideo && motor.Tiempo > 1.2, 10);
                    motor.MarcarInicio();
                    await Hasta(() => motor.Tiempo > (video.Inicio ?? 0) + 1.6, 10);
                    motor.MarcarFin();
                    Anotar(video.Inicio > 0.8 && video.Fin > video.Inicio + 1, $"recorte marcado: de {video.Inicio:0.0} a {video.Fin:0.0}");
                    motor.VolverAlFondo();
                    motor.OlvidarPosicion(video);
                    motor.AlternarEncadenado(video);
                    motor.Lanzar(video);
                    Anotar(await Hasta(() => motor.EnPantalla == mensaje && motor.EsMensaje, 12),
                        "al llegar a la marca de fin lanza sola la pieza siguiente");
                    motor.QuitarRecorte(video);
                    motor.AlternarEncadenado(video);
                    motor.VolverAlFondo();
                }

                // Guardar, abrir y reunir archivos
                var temporal = Path.Combine(Path.GetDirectoryName(informe)!, "funcion.proyectapp");
                var cuantas = motor.Piezas.Count;
                Anotar(motor.GuardarComo(temporal) && File.Exists(temporal), "función guardada en un archivo");
                motor.Nueva();
                Anotar(motor.Piezas.Count == 0, "función nueva: lista vacía");
                Anotar(motor.Abrir(temporal) && motor.Piezas.Count == cuantas, $"función abierta de nuevo: {motor.Piezas.Count} piezas");
                video = motor.Piezas.First(p => p.Tipo == TipoPieza.Video);
                var reunidos = Path.Combine(Path.GetDirectoryName(informe)!, "reunidos");
                Directory.CreateDirectory(reunidos);
                await motor.Reunir(reunidos);
                var dentro = motor.Piezas.Where(p => p.Tipo != TipoPieza.Texto).All(p => p.Ruta.StartsWith(reunidos) && File.Exists(p.Ruta));
                Anotar(dentro && Directory.GetFiles(reunidos, "*.proyectapp").Length == 1, "archivos reunidos en una carpeta: " + (motor.Nota ?? motor.Aviso));

                // Ventana de control a la vista
                await Hasta(() => motor.MiniaturasDeLista.Count >= 2, 10);
                motor.Lanzar(video);
                await Hasta(() => motor.EsVideo && motor.Tiempo > 1.5, 10);
                ventana.CerrarSalida();
                await Task.Delay(600);
                Anotar(!ventana.SalidaAbierta && !motor.EsVideo, "cerrar la salida con un vídeo en marcha lo detiene sin problemas");
                motor.Seleccionar(video);
                await Hasta(() => !motor.SacandoFotogramas.Contains(video.Id) && motor.Fotogramas.ContainsKey(video.Id), 40);
                await Task.Delay(300);
                await Capturar("4-control");
                ventana.AbrirAjustes();
                await Task.Delay(1500);
                await Capturar("8-ajustes");
                ventana.CerrarAjustes();

                // YouTube: reconocer enlaces, añadirlos, proyectarlos con el reproductor oficial
                Anotar(YouTube.Id("https://www.youtube.com/watch?v=aqz-KE-bpKQ&t=30") == "aqz-KE-bpKQ"
                       && YouTube.Id("youtu.be/aqz-KE-bpKQ") == "aqz-KE-bpKQ"
                       && YouTube.Id("https://m.youtube.com/shorts/aqz-KE-bpKQ?si=abc") == "aqz-KE-bpKQ"
                       && YouTube.Id("https://vimeo.com/123456") == null
                       && YouTube.Id("https://www.youtube.com/watch?v=corto") == null
                       && YouTube.Inicio("https://youtu.be/aqz-KE-bpKQ?t=1m30s") == 90,
                    "enlaces de YouTube reconocidos (watch, youtu.be, shorts, minuto de inicio)");
                Anotar(YouTube.IdiomaValido("ES") == "es" && YouTube.IdiomaValido("pt-BR") == "pt-BR" && YouTube.IdiomaValido("auto") == "auto"
                       && YouTube.IdiomaValido("es');alert(1)//") == null && YouTube.IdiomaValido("") == null,
                    "idiomas de subtítulos de YouTube validados");
                var enlace = motor.AgregarYouTube("https://youtu.be/aqz-KE-bpKQ?t=30");
                if (enlace != null) motor.FijarSubtitulosYouTube(enlace, "en");
                Anotar(enlace is { Tipo: TipoPieza.YouTube, Inicio: 30 } && enlace.Ruta == "https://www.youtube.com/watch?v=aqz-KE-bpKQ",
                    "enlace de YouTube añadido a la lista");
                if (enlace != null)
                {
                    var conDatos = await Hasta(() => motor.MiniaturasDeLista.ContainsKey(enlace.Id) || motor.Problemas.ContainsKey(enlace.Id), 20);
                    Escribir((conDatos && enlace.Nombre != "Vídeo de YouTube" ? "OK    " : "AVISO ") + $"título y miniatura de YouTube: «{enlace.Nombre}»"
                             + (motor.Problemas.TryGetValue(enlace.Id, out var problemaYt) ? " · " + problemaYt.Texto : ""));
                    motor.Lanzar(enlace);
                    var suena = await Hasta(() => motor.WebSonando && motor.Tiempo > 31, 45);
                    Escribir((suena ? "OK    " : "AVISO ") + $"YouTube en la salida: {motor.EstadoWeb}, {motor.Tiempo:0.0} de {motor.Duracion:0} s"
                             + (motor.Aviso != null ? " · " + motor.Aviso : ""));
                    await Capturar("9-youtube");
                    if (suena && motor.EsVideo && motor.EnWeb)
                    {
                        motor.AlternarPausa();
                        await Task.Delay(1500);
                        var quieto = motor.Tiempo;
                        await Task.Delay(1500);
                        Anotar(!motor.Reproduciendo && Math.Abs(motor.Tiempo - quieto) < 0.3, $"pausa con YouTube: {quieto:0.0} → {motor.Tiempo:0.0}");
                        motor.AlternarPausa();
                        motor.Buscar(120);
                        var salto = await Hasta(() => motor.Tiempo is >= 119 and < 140, 10);
                        Anotar(salto, $"saltar en YouTube: {motor.Tiempo:0.0} s");
                        motor.AlternarNegro();
                        await Task.Delay(600);
                        var enNegro = motor.Negro && !motor.Reproduciendo;
                        motor.AlternarNegro();
                        await Task.Delay(1500);
                        Anotar(enNegro && motor.Reproduciendo, "negro con YouTube y vuelta");
                    }
                    motor.VolverAlFondo();
                    Anotar(!motor.EnWeb && motor.Contenido == Contenido.Fondo, "volver al fondo detiene YouTube");
                    Anotar(Funcion.DeJson(motor.Funcion.AJson()).Piezas.Any(p => p.Tipo == TipoPieza.YouTube && p.Ruta == enlace.Ruta && p.Inicio == 30 && p.SubtitulosYouTube == "en"),
                        "el enlace se guarda con la función, con sus subtítulos");
                    motor.Quitar(enlace);
                }
                motor.FijarColorFondo(null);
                Anotar(true, "FIN");
            }
            catch (Exception error)
            {
                Anotar(false, "excepción en la autoprueba: " + error);
            }
        }, DispatcherPriority.Background);
    }
}
