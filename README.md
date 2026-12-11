# HanScan

Herramienta para Windows que lee texto en hangul desde una captura de pantalla y
muestra, en un solo lugar:

1. **Coreano** (texto reconocido)
2. **Romanización** (RR, estilo revisado)
3. **Español** (traducción)

La idea es capturar una frase o un párrafo corto con `Win + Shift + S` y ver el
resultado al instante, sin copiar y pegar entre páginas.

## Por qué existe

Aprender coreano leyendo series, juegos o textos suele implicar tres pasos
manuales: capturar, pasarlo por un OCR y después buscar la traducción. HanScan
junta ese flujo en una ventana: escucha el portapapeles, reconoce el hangul,
romaniza y traduce.

Además, el coreano se puede **copiar con un clic** para contrastarlo con otras
herramientas (por ejemplo, el traductor de Google).

## Capturas

> Reemplazá estas imágenes por las tuyas en la carpeta `docs/`.

![Panel principal con el resultado](docs/captura-panel.png)

![Historial de traducciones](docs/captura-historial.png)

![Botones para copiar cada sección](docs/captura-copiar.png)

## Descarga

La versión lista para usar se publica como **ZIP portable para Windows x64** en
[Releases](https://github.com/SantinoPassarini/HanScan/releases):

1. Descargá `HanScan-<versión>-win-x64.zip`.
2. Descomprimilo en cualquier carpeta (no hace falta instalador ni permisos de
   administrador).
3. Abrí `HanScan.exe`.

El ZIP incluye Tesseract y el runtime de .NET, así que no hay que instalar nada
más. Podés verificar la descarga con el `SHA256SUMS.txt` que acompaña al ZIP.

### Aviso de SmartScreen

El ejecutable todavía no está firmado digitalmente. La primera vez, Windows
puede mostrar *"Windows protegió tu PC"*: elegí **Más información → Ejecutar de
todas formas**. Si Windows 11 tiene **Control de aplicaciones inteligentes**
(Smart App Control) activado, puede bloquear la aplicación sin ofrecer esa
opción.

## Cómo funciona

```
Captura (Win+Shift+S)
        │
        ▼
Portapapeles  ──►  ClipboardMonitor detecta la imagen
        │
        ▼
OCR (Tesseract) ──►  PSM automático: prueba 3, 6, 7 y 8 y elige el mejor
        │
        ▼
Normalización ──►  limpia ruido, arregla espacios y pasa a NFC
        │
        ├──► Romanización local (Romanization.NET, sin internet)
        │
        └──► Traducción (servicio HanScan) ──► Español
        │
        ▼
Ventana: COREANO / ROMANIZACIÓN / ESPAÑOL
```

### Selección automática de PSM

Tesseract no tiene un único modo de segmentación que sirva para todo. HanScan
corre en paralelo los modos **3** (texto libre), **6** (bloque), **7** (una
línea) y **8** (una palabra), y puntúa cada resultado:

- **limpieza**: proporción de hangul sobre ruido (números y símbolos sueltos).
- **confianza**: confianza media de las palabras con hangul.
- **cobertura**: ante lecturas parecidas, gana la que trajo más texto.

El modo 8 solo compite si no leyó mucho menos que los demás, para que no gane
devolviendo una palabra y comiéndose el resto de la frase. Con la variable de
entorno `HANSCAN_DEBUG_PSM=1` se puede ver el puntaje de cada modo en la consola.

## Arquitectura

| Carpeta | Responsabilidad |
|---|---|
| `Program.cs` | Punto de entrada, comandos de consola y arranque de la GUI |
| `Capture/` | Escucha del portapapeles y lectura/guardado de la imagen |
| `OCR/` | Tesseract (`OcrService`), selector automático (`OcrAutoSelector`), normalización del texto, cola de capturas |
| `Recognition/` | Pipeline compartido: OCR → normalización → romanización → traducción |
| `Translation/` | Romanizador local, cliente del proxy de traducción y configuración |
| `Gui/` | Ventana WinForms (panel actual, historial, pausa y copiado) |

El pipeline (`RecognitionPipeline`) lo usan tanto la consola como la ventana,
así el comportamiento es el mismo en todos los comandos.

## Requisitos

### Para usar el ZIP

- **Windows 10/11 x64**. No hace falta instalar .NET ni Tesseract: viajan
  dentro del ZIP.

### Para compilar desde el código

- **.NET 10 SDK**
- **Tesseract 5** con el modelo de idioma `kor` (`kor.traineddata`)

Tesseract se busca en este orden: la copia incluida en `tesseract\` junto al
ejecutable, `--tesseract <ruta>`, la variable `TESSERACT_PATH`, el `PATH`, y
las carpetas típicas de instalación (`C:\Program Files\Tesseract-OCR`).

La traducción usa el servicio de HanScan y viene configurada de fábrica: no
requiere cuenta ni clave. Sin conexión, la app igual funciona y muestra coreano
y romanización.

## Traducción

La traducción la resuelve un proxy propio que guarda la clave de Azure
Translator en el servidor. El usuario final nunca configura credenciales y la
clave no viaja en el cliente ni en el ZIP.

El proxy es una Azure Function que vive en [`proxy/`](proxy/README.md). Para
probar contra un proxy local, definí la variable de entorno `HANSCAN_PROXY_URL`:

```powershell
$env:HANSCAN_PROXY_URL = 'http://localhost:7071'
```

## Uso

```text
dotnet run -- gui                 # Ventana que escucha el portapapeles
dotnet run -- ocr <imagen>        # OCR sobre un archivo
dotnet run -- clipboard           # OCR sobre la imagen del portapapeles
dotnet run -- listen              # Escucha el portapapeles en la consola
dotnet run -- translate "나도 사랑해"   # Traduce un texto sin OCR
dotnet run -- translate --check   # Verifica el servicio de traducción
```

Con el ZIP, reemplazá `dotnet run --` por `HanScan.exe`:

```text
HanScan.exe ocr "C:\ruta\imagen.jpg"
HanScan.exe ocr "C:\ruta\imagen.jpg" --no-translate
```

Opciones principales:

| Opción | Descripción |
|---|---|
| `--psm <1-13>` | Fuerza un modo de Tesseract (por defecto es automático) |
| `--lang <idioma>` | Idioma de Tesseract (por defecto `kor`) |
| `--tesseract <ruta>` | Ruta a `tesseract.exe` |
| `--no-translate` | Muestra solo coreano y romanización |
| `--raw` | Texto crudo del OCR, sin normalizar ni traducir (solo consola) |
| `--check` | Solo en `translate`: verifica el servicio de traducción |

### Ventana

- Arranca **escuchando** el portapapeles.
- Se captura con `Win + Shift + S` o copiando una imagen.
- **Pausar/Reanudar**: mientras está pausada se ignoran las capturas nuevas, pero
  lo último reconocido sigue visible.
- **Copiar**: un botón por sección (coreano, romanización, español).
- **Historial**: las últimas 20 traducciones, con texto seleccionable. Se puede
  limpiar la vista actual o vaciar todo el historial.
- La **X** cierra la aplicación completa.

## Publicar una release

Desde la raíz del repositorio, con Tesseract instalado:

```powershell
.\publish.ps1
```

El script:

- publica `HanScan.exe` self-contained para `win-x64` (single-file);
- copia `tesseract.exe`, sus DLL y los modelos `kor`, `eng` y `osd` en
  `tesseract\`;
- agrega `LICENSE.txt`, `THIRD-PARTY-NOTICES.txt` y `LEEME.txt`;
- genera `dist\HanScan-<versión>-win-x64.zip` y `dist\SHA256SUMS.txt`.

Si Tesseract no está en una ubicación típica, pasá la carpeta:

```powershell
.\publish.ps1 -TesseractPath 'D:\Tesseract-OCR'
```

El perfil de publicación también está disponible en
`Properties\PublishProfiles\win-x64.pubxml`.

## Limitaciones

- El historial vive en memoria: al cerrar la app se pierde.
- La calidad depende de la captura. Fondos con mucho ruido, texto muy chico o
  logotipos pueden confundir al OCR.
- La traducción depende del servicio de HanScan; los errores de red o de cuota
  se muestran sin perder el coreano ni la romanización.
- El ZIP no está firmado digitalmente: Windows puede mostrar el aviso de
  SmartScreen la primera vez.
- El primer arranque del ejecutable puede tardar unos segundos porque el
  runtime self-contained se extrae a una carpeta temporal.

## Estado

MVP funcionando: GUI, historial, pausa, copiado por sección, PSM automático y
traducción sin configuración para el usuario final. El empaquetado portable
(`publish.ps1`) genera el ZIP con Tesseract incluido y las licencias. Pendiente:
firma de código.

## Licencia

El código de HanScan está bajo la licencia **MIT** (ver `LICENSE`). Las
dependencias de terceros se detallan en `THIRD-PARTY-NOTICES.txt`: Tesseract OCR
(Apache 2.0), Romanization.NET (MIT) y el runtime de .NET (MIT).
