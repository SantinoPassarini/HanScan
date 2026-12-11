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

Los límites viven en memoria y se reinician al reiniciar la instancia.

## Seguridad

- La key **no** está en el código, en el repositorio ni en el ZIP de HanScan.
- El endpoint es anónimo a propósito: el cliente no puede guardar secretos de
  forma segura. Se protege con límites de tamaño, cuota por IP y presupuesto
  diario.
- No se registra el texto recibido ni el traducido.
