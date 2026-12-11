# HanScan Proxy

Servicio de traducción coreano → español que usa HanScan. Es una Azure Function
que guarda la key de Azure Translator en Azure y expone un endpoint HTTP sin
autenticación para el cliente. HanScan nunca ve la key.

```
HanScan.exe  ──POST /api/translate──▶  Function App  ──▶  Azure Translator
```

## Requisitos

- .NET 10 SDK.
- Azure Functions Core Tools 4.x (`func`).
- Una key de Azure Translator del autor del proyecto.

## Probar en local

1. Creá `local.settings.json` a partir de la plantilla:

   ```powershell
   Copy-Item local.settings.json.example local.settings.json
   ```

2. Completá `TRANSLATOR_KEY` y `TRANSLATOR_REGION` con los valores del recurso
   de Translator. El archivo está en `.gitignore`: no se sube al repositorio.

3. Levantá el proxy desde esta carpeta:

   ```powershell
   func start
   ```

4. Probá los endpoints:

   ```powershell
   Invoke-RestMethod http://localhost:7071/api/health

   Invoke-RestMethod -Method Post http://localhost:7071/api/translate `
     -ContentType 'application/json' `
     -Body '{"text":"나도 사랑해"}'
   ```

   Respuesta:

   ```json
   {
     "translation": "Yo también te quiero",
     "from": "ko",
     "to": "es"
   }
   ```

## Endpoints

### `POST /api/translate`

```json
{ "text": "texto en coreano" }
```

- Solo traduce `ko` → `es`.
- Texto máximo: 2000 caracteres.
- Cuerpo máximo: 16 KB.
- Respuesta correcta: `{ "translation": "...", "from": "ko", "to": "es" }`.
- Errores: `{ "error": "..." }` con estado 400, 413, 415, 429, 502, 503 o 504.

### `GET /api/health`

Devuelve `200` con `{ "status": "ok", "configured": true, ... }` si la key está
configurada, o `503` con `"status": "degraded"` si falta.

## Configuración

| Variable | Default | Descripción |
|---|---|---|
| `TRANSLATOR_KEY` | — | Key del recurso de Azure Translator. Obligatoria. |
| `TRANSLATOR_REGION` | `brazilsouth` | Región del recurso. Puede quedar vacía. |
| `TRANSLATOR_ENDPOINT` | `https://api.cognitive.microsofttranslator.com` | Endpoint del traductor. |
| `MAX_TEXT_LENGTH` | `2000` | Máximo de caracteres por solicitud. |
| `RATE_LIMIT_PER_MINUTE` | `20` | Solicitudes por IP por minuto. |
| `MAX_CHARS_PER_DAY` | `200000` | Presupuesto diario de caracteres por instancia. |

Los límites viven en memoria y se reinician al reiniciar la instancia. Son una
primera barrera contra el abuso, no un sistema de cuotas exacto. Conviene
configurar además una alerta de presupuesto en Azure.

## Crear la Function App en Azure

En el portal: **Crear un recurso → Function App**.

| Opción | Valor |
|---|---|
| Publish | Code |
| Stack | .NET |
| Version | .NET 10 (isolated) |
| Hosting | Flex Consumption |
| Region | Brazil South si está disponible; si no, una región cercana |
| Authentication | Off (el endpoint tiene que ser anónimo) |
| Storage | Crear una cuenta nueva (la usa el runtime) |
| Application Insights | Opcional, recomendado para ver errores |

> En Linux, .NET 10 requiere **Flex Consumption**. El plan Consumption clásico
> solo llega hasta .NET 9.

Después de crearla, en **Configuration → Environment variables** agregar:

| Nombre | Valor |
|---|---|
| `TRANSLATOR_KEY` | Key del recurso de Translator (no compartirla por chat). |
| `TRANSLATOR_REGION` | Región del recurso, por ejemplo `brazilsouth`. |
| `TRANSLATOR_ENDPOINT` | `https://api.cognitive.microsofttranslator.com` (opcional). |

No hace falta habilitar autenticación de App Service: HanScan no envía tokens.

## Publicar

1. Iniciar sesión en Azure (si hace falta):

   ```powershell
   az login
   ```

2. Publicar desde esta carpeta:

   ```powershell
   func azure functionapp publish <nombre-de-la-function-app>
   ```

3. Verificar la URL pública:

   ```powershell
   Invoke-RestMethod https://<nombre>.azurewebsites.net/api/health
   ```

La URL `https://<nombre>.azurewebsites.net/api/translate` es la que usa HanScan
por defecto. Para apuntar a otro proxy (por ejemplo, uno local), definí
`HANSCAN_PROXY_URL` en el equipo donde corre HanScan.

## Seguridad

- La key **no** va en el código, en el repositorio ni en el ZIP de HanScan.
- `local.settings.json` está ignorado por git.
- El endpoint es anónimo a propósito: el cliente no puede guardar secretos de
  forma segura. Se protege con límites de tamaño, cuota por IP y presupuesto
  diario.
- No se registra el texto recibido ni el traducido.
