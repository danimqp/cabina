# Proyectapp

App para proyectar cortometrajes e imágenes, uno tras otro, en muestras, cineclubes y cine comunitario.
Una sola app para **Windows y Mac**, con el motor de vídeo de VLC dentro (no hace falta instalar VLC).

App desarrollada por [Muyuna.org](https://muyuna.org).

## Descargar

https://github.com/danimqp/cabina/releases/tag/proyectapp

- **Windows:** `Proyectapp-Instalador.exe` (o `Proyectapp-Windows.zip`, que funciona sin instalar).
- **Mac con Apple Silicon:** `Proyectapp-Mac.dmg`. **Mac con Intel:** `Proyectapp-Mac-Intel.dmg`.

La primera vez, Windows («Más información» > «Ejecutar de todas formas») y macOS
(Ajustes del Sistema > Privacidad y seguridad > «Abrir igualmente») avisan de que la app no está firmada.

## Qué hace

- Lista de vídeos, imágenes y mensajes de texto; se ordena arrastrando con el ratón y se edita también mientras se proyecta.
- Cada pieza se lanza a mano; al terminar un vídeo la pantalla vuelve sola al fondo.
- NEGRO, pausa, barra de tiempo, volumen general y por vídeo, seguir donde se cortó.
- Mensajes rápidos y cuenta atrás; música de espera; imagen y color de fondo; salida de sonido propia.
- Subtítulos, recorte de inicio y fin, encadenar piezas, comprobar archivos, reunirlos en una carpeta.
- Miniaturas que se recorren con el ratón y tira de fotogramas del vídeo seleccionado (pulsa uno para lanzar desde ahí); miniatura de lo que ve el público; mini control flotante.
- Presentaciones: PDF directamente; PowerPoint (.pptx, .ppt), Keynote (.key) y OpenDocument (.odp) se convierten solos a PDF con Keynote o PowerPoint si están instalados, o con LibreOffice (gratis). Se pasan con →, Av Pág, espacio o un mando de presentaciones; ← o Re Pág para volver. Encima de la barra se ven todas las diapositivas (pulsa una para ir a ella), también en la lista, y al relanzarla sigue donde se quedó.
- Vídeos de YouTube: Añadir > Enlace de YouTube, pegar un enlace con Ctrl/⌘ + V o arrastrarlo desde el navegador. Se proyectan con el reproductor oficial de YouTube: necesitan internet durante toda la función, pueden llevar anuncios y no usan el encuadre de la app. Al terminar, la salida vuelve sola al fondo. Cada enlace puede llevar subtítulos de YouTube (menú ··· > Subtítulos de YouTube), si el vídeo los tiene.
- Encima de la barra de tiempo, los fotogramas del vídeo en pantalla: el que se está viendo queda marcado y pulsar otro salta ahí.
- Lista: arrastrar para ordenar, flechas ↑ ↓ para elegir pieza, Alt (⌥) + flechas para moverla, vista previa grande al pasar el ratón por la miniatura.
- Ajustar proyección: imagen de prueba, elegir la pantalla de salida, encuadre (imagen completa, llenar la pantalla o quitar las bandas negras que trae el vídeo), tamaño, posición y márgenes. Se guarda con la función.
- Formatos de VLC: MP4, MOV, MKV, AVI, WMV, MPG, WebM…

Hecho con .NET 8, Avalonia y LibVLCSharp. LibVLC se distribuye bajo licencia LGPL 2.1 (videolan.org).
