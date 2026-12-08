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
        └──► Traducción (Azure Translator) ──► Español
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
| `Translation/` | Romanizador local, cliente de Azure Translator y configuración |
| `Gui/` | Ventana WinForms (panel actual, historial, pausa y copiado) |

El pipeline (`RecognitionPipeline`) lo usan tanto la consola como la ventana,
así el comportamiento es el mismo en todos los comandos.

## Requisitos

- **Windows**
- **.NET 10** (el proyecto apunta a `net10.0-windows`)
- **Tesseract 5** instalado, con el modelo de idioma `kor` (`kor.traineddata`)

Tesseract se busca en este orden: `--tesseract <ruta>`, la variable
`TESSERACT_PATH`, el `PATH`, y las carpetas típicas de instalación
(`C:\Program Files\Tesseract-OCR`).

La traducción necesita una cuenta de **Azure Translator**. Sin credenciales la
app igual funciona: muestra coreano y romanización.

## Configuración de Azure

Creá `%APPDATA%\HanScan\settings.json`:

```json
{
  "azure": {
    "key": "TU_KEY",
    "region": "brazilsouth",
    "endpoint": "https://api.cognitive.microsofttranslator.com"
  }
}
```

Las variables de entorno tienen prioridad y permiten no guardar la key en disco:

- `HANSCAN_AZURE_KEY`
- `HANSCAN_AZURE_REGION`
- `HANSCAN_AZURE_ENDPOINT`

La key nunca se muestra en pantalla ni se guarda en el repositorio.

## Uso

```text
dotnet run -- gui                 # Ventana que escucha el portapapeles
dotnet run -- ocr <imagen>        # OCR sobre un archivo
dotnet run -- clipboard           # OCR sobre la imagen del portapapeles
dotnet run -- listen              # Escucha el portapapeles en la consola
dotnet run -- translate "나도 사랑해"   # Traduce un texto sin OCR
dotnet run -- translate --check   # Verifica la conexión con Azure
```

Opciones principales:

| Opción | Descripción |
|---|---|
| `--psm <1-13>` | Fuerza un modo de Tesseract (por defecto es automático) |
| `--lang <idioma>` | Idioma de Tesseract (por defecto `kor`) |
| `--tesseract <ruta>` | Ruta a `tesseract.exe` |
| `--no-translate` | Muestra solo coreano y romanización |
| `--raw` | Texto crudo del OCR, sin normalizar ni traducir (solo consola) |
| `--check` | Solo en `translate`: verifica la conexión con Azure |

### Ventana

- Arranca **escuchando** el portapapeles.
- Se captura con `Win + Shift + S` o copiando una imagen.
- **Pausar/Reanudar**: mientras está pausada se ignoran las capturas nuevas, pero
  lo último reconocido sigue visible.
- **Copiar**: un botón por sección (coreano, romanización, español).
- **Historial**: las últimas 20 traducciones, con texto seleccionable. Se puede
  limpiar la vista actual o vaciar todo el historial.
- La **X** cierra la aplicación completa.

## Limitaciones

- El historial vive en memoria: al cerrar la app se pierde.
- La calidad depende de la captura. Fondos con mucho ruido, texto muy chico o
  logotipos pueden confundir al OCR.
- La traducción depende de Azure; los errores de red o de cuota se muestran sin
  perder el coreano ni la romanización.
- Tesseract es una dependencia externa (todavía no se empaqueta en un
  ejecutable único).

## Estado

MVP funcionando: GUI, historial, pausa, copiado por sección y PSM automático.
Pendiente para publicar un release: empaquetar el ejecutable, incluir Tesseract
en el ZIP y definir la licencia.
