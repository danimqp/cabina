using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Avalonia.Media.Imaging;

namespace Proyectapp;

/// Lo que hay que saber de un enlace de YouTube antes de proyectarlo.
public sealed record DatosYouTube(string? Titulo, Bitmap? Miniatura, Problema? Problema);

/// Enlaces de YouTube: reconocerlos, pedir su título y miniatura y servir la página del reproductor.
/// Se usa el reproductor oficial que YouTube permite insertar; no se descarga nada.
public static partial class YouTube
{
    private static readonly HttpClient Red = new() { Timeout = TimeSpan.FromSeconds(12) };

    [GeneratedRegex(@"^[A-Za-z0-9_-]{11}$")]
    private static partial Regex FormaDeId();

    /// Identificador de 11 caracteres de un enlace de YouTube, o null si no lo es.
    /// Admite youtube.com/watch?v=, youtu.be/, /shorts/, /embed/, /live/ y las versiones móvil y sin cookies.
    public static string? Id(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return null;
        var limpio = texto.Trim();
        if (!limpio.Contains("://", StringComparison.Ordinal)) limpio = "https://" + limpio;
        if (!Uri.TryCreate(limpio, UriKind.Absolute, out var uri)) return null;
        var host = uri.Host.ToLowerInvariant();
        if (host.StartsWith("www.", StringComparison.Ordinal)) host = host[4..];
        if (host.StartsWith("m.", StringComparison.Ordinal)) host = host[2..];
        if (host.StartsWith("music.", StringComparison.Ordinal)) host = host[6..];
        string? id = null;
        var partes = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (host == "youtu.be")
        {
            id = partes.FirstOrDefault();
        }
        else if (host is "youtube.com" or "youtube-nocookie.com")
        {
            if (partes.Length >= 2 && partes[0] is "shorts" or "embed" or "live" or "v") id = partes[1];
            else if (partes.FirstOrDefault() == "watch") id = Parametro(uri, "v");
        }
        return id != null && FormaDeId().IsMatch(id) ? id : null;
    }

    /// Segundo de inicio que trae el enlace (t=90, t=1m30s, start=90), si lo trae.
    public static double? Inicio(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return null;
        var limpio = texto.Trim();
        if (!limpio.Contains("://", StringComparison.Ordinal)) limpio = "https://" + limpio;
        if (!Uri.TryCreate(limpio, UriKind.Absolute, out var uri)) return null;
        var t = Parametro(uri, "t") ?? Parametro(uri, "start");
        if (string.IsNullOrEmpty(t)) return null;
        if (double.TryParse(t.TrimEnd('s'), NumberStyles.Float, CultureInfo.InvariantCulture, out var solo)) return solo > 0 ? solo : null;
        var m = Regex.Match(t, @"^(?:(\d+)h)?(?:(\d+)m)?(?:(\d+)s)?$");
        if (!m.Success) return null;
        double Valor(int g) => m.Groups[g].Success ? double.Parse(m.Groups[g].Value, CultureInfo.InvariantCulture) : 0;
        var total = Valor(1) * 3600 + Valor(2) * 60 + Valor(3);
        return total > 0 ? total : null;
    }

    public static string Direccion(string id) => "https://www.youtube.com/watch?v=" + id;

    [GeneratedRegex(@"^[a-z]{2,3}(-[A-Za-z]{2,4})?$")]
    private static partial Regex FormaDeIdioma();

    /// Idiomas que se ofrecen en el menú; cualquier otro código se puede escribir a mano.
    public static readonly (string Codigo, string Nombre)[] Idiomas =
    {
        ("es", "Español"), ("en", "Inglés"), ("pt", "Portugués"), ("fr", "Francés"), ("qu", "Quechua"),
    };

    /// "auto", o un código de idioma limpio ("es", "pt-BR"); cualquier otra cosa, null (apagados).
    public static string? IdiomaValido(string? valor)
    {
        if (string.IsNullOrWhiteSpace(valor)) return null;
        var limpio = valor.Trim();
        if (limpio.Equals("auto", StringComparison.OrdinalIgnoreCase)) return "auto";
        var partes = limpio.Split('-', 2);
        limpio = partes[0].ToLowerInvariant() + (partes.Length > 1 ? "-" + partes[1] : "");
        return FormaDeIdioma().IsMatch(limpio) ? limpio : null;
    }

    public static string NombreDeSubtitulos(string? valor) => valor switch
    {
        null => "apagados",
        "auto" => "los del vídeo",
        _ => Idiomas.FirstOrDefault(i => i.Codigo == valor).Nombre?.ToLowerInvariant() ?? valor,
    };

    private static string? Parametro(Uri uri, string nombre)
    {
        foreach (var par in uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var i = par.IndexOf('=');
            var clave = i < 0 ? par : par[..i];
            if (clave == nombre) return i < 0 ? "" : Uri.UnescapeDataString(par[(i + 1)..]);
        }
        return null;
    }

    /// Título y miniatura, y si YouTube deja insertar el vídeo. Sin conexión no es un problema grave:
    /// el enlace se queda en la lista y se vuelve a comprobar con «Comprobar».
    public static async Task<DatosYouTube> Datos(string id)
    {
        string? titulo = null;
        Problema? problema = null;
        try
        {
            using var respuesta = await Red.GetAsync("https://www.youtube.com/oembed?format=json&url=" + Uri.EscapeDataString(Direccion(id)));
            if (respuesta.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                problema = new Problema("YOUTUBE NO DEJA PROYECTAR ESTE VÍDEO FUERA DE SU WEB", true);
            }
            else if (respuesta.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.BadRequest)
            {
                problema = new Problema("ESTE VÍDEO DE YOUTUBE NO EXISTE O ES PRIVADO", true);
            }
            else if (respuesta.IsSuccessStatusCode)
            {
                using var json = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
                if (json.RootElement.TryGetProperty("title", out var t)) titulo = t.GetString();
            }
        }
        catch
        {
            return new DatosYouTube(null, null, new Problema("Sin conexión: no se pudo comprobar en YouTube", false));
        }

        Bitmap? miniatura = null;
        foreach (var calidad in new[] { "hqdefault", "mqdefault" })
        {
            try
            {
                var datos = await Red.GetByteArrayAsync($"https://i.ytimg.com/vi/{id}/{calidad}.jpg");
                miniatura = new Bitmap(new MemoryStream(datos));
                break;
            }
            catch
            {
                // se prueba la siguiente calidad
            }
        }
        return new DatosYouTube(titulo, miniatura, problema);
    }

    // =====================================================================
    // Página del reproductor
    // =====================================================================

    private static TcpListener? servidor;
    private static readonly object Cerrojo = new();

    /// Dirección local de la página del reproductor. YouTube exige que la página que lo inserta
    /// tenga una dirección de verdad (sin ella responde con el error 153), así que la app la sirve
    /// ella misma en este ordenador, solo para sí misma.
    public static string Pagina()
    {
        lock (Cerrojo)
        {
            if (servidor == null)
            {
                servidor = new TcpListener(IPAddress.Loopback, 0);
                servidor.Start();
                _ = Task.Run(Atender);
            }
            var puerto = ((IPEndPoint)servidor.LocalEndpoint).Port;
            return $"http://127.0.0.1:{puerto}/reproductor.html";
        }
    }

    private static async Task Atender()
    {
        var escucha = servidor!;
        while (true)
        {
            TcpClient cliente;
            try
            {
                cliente = await escucha.AcceptTcpClientAsync();
            }
            catch
            {
                return;
            }
            _ = Task.Run(async () =>
            {
                using var c = cliente;
                try
                {
                    var flujo = c.GetStream();
                    flujo.ReadTimeout = 3000;
                    var buffer = new byte[4096];
                    var leidos = await flujo.ReadAsync(buffer);
                    var peticion = Encoding.ASCII.GetString(buffer, 0, leidos);
                    var ruta = peticion.Split(' ').ElementAtOrDefault(1) ?? "";
                    var cuerpo = ruta.StartsWith("/reproductor.html", StringComparison.Ordinal) ? Encoding.UTF8.GetBytes(Html) : Array.Empty<byte>();
                    var estado = cuerpo.Length > 0 ? "200 OK" : "404 Not Found";
                    var cabecera = $"HTTP/1.1 {estado}\r\nContent-Type: text/html; charset=utf-8\r\nContent-Length: {cuerpo.Length}\r\n" +
                                   "Cache-Control: no-store\r\nReferrer-Policy: strict-origin-when-cross-origin\r\nConnection: close\r\n\r\n";
                    await flujo.WriteAsync(Encoding.ASCII.GetBytes(cabecera));
                    if (cuerpo.Length > 0) await flujo.WriteAsync(cuerpo);
                }
                catch
                {
                    // conexión perdida: el visor reintenta
                }
            });
        }
    }

    /// Página con el reproductor oficial (IFrame API), sin controles, sin vídeos relacionados y sin teclado.
    /// Avisa a la app de cada cambio con invokeCSharpAction.
    private const string Html = """
<!doctype html>
<html><head><meta charset="utf-8"><meta name="referrer" content="strict-origin-when-cross-origin">
<style>html,body{margin:0;height:100%;background:#000;overflow:hidden;cursor:none}#p,iframe{position:fixed;inset:0;width:100%;height:100%;border:0}</style>
</head><body><div id="p"></div><script>
function enviar(o){try{invokeCSharpAction(JSON.stringify(o));}catch(e){}}
var reproductor=null,pendiente=null,silenciado=false,vigilancia=null;
function hueco(){if(!document.getElementById('p')){var d=document.createElement('div');d.id='p';document.body.appendChild(d);}}
var tag=document.createElement('script');tag.src='https://www.youtube.com/iframe_api';
tag.onerror=function(){enviar({e:'error',c:-1});};document.head.appendChild(tag);
window.onYouTubeIframeAPIReady=function(){enviar({e:'api'});if(pendiente){var p=pendiente;pendiente=null;cargar(p[0],p[1],p[2],p[3],p[4]);}};
var subtitulos=null;
function aplicarSubtitulos(){
  if(!reproductor)return;
  try{
    if(!subtitulos){reproductor.unloadModule('captions');reproductor.unloadModule('cc');return;}
    reproductor.loadModule('captions');
    if(subtitulos!=='auto')reproductor.setOption('captions','track',{languageCode:subtitulos});
  }catch(e){}
}
window.fijarSubtitulos=function(cc){subtitulos=cc||null;aplicarSubtitulos();};
window.cargar=function(id,desde,hasta,vol,cc){
  if(!window.YT||!YT.Player){pendiente=[id,desde,hasta,vol,cc];return;}
  detener();hueco();silenciado=false;window.probado=false;window.conSubtitulos=false;subtitulos=cc||null;
  var v={autoplay:1,controls:0,disablekb:1,fs:0,iv_load_policy:3,rel:0,playsinline:1,modestbranding:1,cc_load_policy:subtitulos?1:0,origin:location.origin};
  if(subtitulos&&subtitulos!=='auto'){v.cc_lang_pref=subtitulos;v.hl=subtitulos;}
  if(desde>0)v.start=Math.floor(desde);
  if(hasta)v.end=Math.ceil(hasta);
  reproductor=new YT.Player('p',{videoId:id,playerVars:v,events:{
    onReady:function(ev){var r=ev.target;r.setVolume(vol);r.unMute();r.playVideo();enviar({e:'listo',d:r.getDuration()});
      clearTimeout(vigilancia);
      // Si no arranca (sin empezar o preparado, no cargando), se reintenta; si sigue quieto, se arranca sin sonido.
      vigilancia=setTimeout(function(){
        if(!reproductor)return;var e=reproductor.getPlayerState();if(e===1||e===3)return;
        reproductor.playVideo();
        vigilancia=setTimeout(function(){
          if(!reproductor)return;var e2=reproductor.getPlayerState();if(e2===1||e2===3)return;
          reproductor.mute();reproductor.playVideo();silenciado=true;enviar({e:'silenciado'});
        },3000);
      },4000);},
    onStateChange:function(ev){
      enviar({e:'estado',s:ev.data,t:reproductor?reproductor.getCurrentTime():0,d:reproductor?reproductor.getDuration():0});
      // El módulo de subtítulos solo existe con el vídeo en marcha: se ajusta la primera vez que arranca.
      if(ev.data===1&&!window.conSubtitulos){window.conSubtitulos=true;setTimeout(aplicarSubtitulos,300);}
      // Ya en marcha sin sonido: se intenta devolverle el sonido; si el sistema lo para, vuelve a ir sin voz.
      if(ev.data===1&&silenciado&&!window.probado){window.probado=true;
        setTimeout(function(){if(!reproductor)return;reproductor.unMute();
          setTimeout(function(){if(!reproductor)return;
            if(reproductor.getPlayerState()===1&&!reproductor.isMuted()){silenciado=false;enviar({e:'consonido'});}
            else{reproductor.mute();reproductor.playVideo();}},900);},600);}
    },
    onError:function(ev){enviar({e:'error',c:ev.data});}}});
};
window.pausar=function(si){if(reproductor){if(si)reproductor.pauseVideo();else reproductor.playVideo();}};
window.irA=function(s){if(reproductor)reproductor.seekTo(s,true);};
window.volumen=function(v){if(reproductor){reproductor.setVolume(v);reproductor.unMute();silenciado=false;}};
window.detener=function(){clearTimeout(vigilancia);if(reproductor){try{reproductor.destroy();}catch(e){}reproductor=null;}var x=document.querySelector('iframe');if(x)x.remove();hueco();};
setInterval(function(){if(reproductor&&reproductor.getCurrentTime){try{enviar({e:'tiempo',t:reproductor.getCurrentTime(),d:reproductor.getDuration(),s:reproductor.getPlayerState()});}catch(e){}}},250);
enviar({e:'pagina'});
</script></body></html>
""";
}
