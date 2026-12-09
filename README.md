# CorrectorTexto

Corrector, traductor y asistente de escritura para **cualquier aplicación de Windows** (Word, Outlook,
Chrome, Edge, WhatsApp, Bloc de notas…). Vive en la bandeja del sistema y en reposo no usa CPU (~12 MB de RAM).
Funciona con Claude, Google Gemini, Groq, OpenRouter, Ollama o LanguageTool (gratis).

## Instalación
La primera vez se abre un **asistente** de 3 pasos: elegir proveedor (o importar la configuración de un compañero),
pegar y probar la clave, y practicar el atajo. Se puede repetir desde el menú del icono → *Configuración guiada…*.

1. Descarga `CorrectorTexto-Setup-X.Y.Z.exe` de la última versión en
   **[Releases](https://github.com/angeloaroni/CorrectorTextoTraductor/releases/latest)**.
2. Ejecútalo. No necesita permisos de administrador ni instalar .NET.
3. Se abre **Ajustes**: elige un proveedor, pega su API key y pulsa **Probar conexión**.

Las actualizaciones se avisan solas (icono de la bandeja → *Actualizar a vX.Y.Z*); tus ajustes se conservan.

## Uso
Selecciona texto en cualquier sitio y pulsa un atajo:

| Atajo | Acción |
|---|---|
| `Ctrl+Alt+Q` | **Paleta de comandos** junto al cursor: escribe para buscar ("ingl" → Traducir al inglés), ↑↓ y Enter; arriba, las acciones usadas recientemente |
| `Ctrl+Alt+C` | Corregir ortografía, tildes y gramática (sin cambiar estilo) |
| `Ctrl+Alt+M` | Mejorar la redacción |
| `Ctrl+Alt+F` | Versión formal / profesional |
| `Ctrl+Alt+T` | Traducir: si el texto está en otro idioma, a tu idioma; si está en tu idioma, eliges con 1, 2, 3 |
| `Ctrl+Alt+R` | **Responder** al mensaje de un cliente en su idioma |
| `Ctrl+Alt+W` | **Revisar antes de enviar**: errores, tono, adjuntos mencionados, huecos sin rellenar, datos y claridad |

El menú incluye además: Cercano, Resumir, Desarrollar, Traducir (7 idiomas), Responder, Revisar antes de enviar,
**Corregir y explicar** (corrige y te dice por qué cada cambio) y tus **acciones propias**.

La app sigue el **modo claro u oscuro de Windows** (ventanas, barra de título y menús), con esquinas
redondeadas e iconos Fluent de Windows 11. El icono de la bandeja indica el estado: ✓ normal, girando
mientras trabaja, ❚❚ en pausa y rojo unos segundos si hay un error.

- **Vista previa**: rojo tachado = se quita, verde = se añade. **Enter** reemplaza, **Copiar**, **Esc** cancela.
  Con los atajos directos el texto se sustituye solo; **Ctrl+Z** en la aplicación lo deshace.
- **Traducciones**: siempre en una ventana (sirve para páginas web que no se pueden editar). Teclas
  **1, 2, 3…** para cambiar de idioma al instante (1 = tu idioma; los demás en Ajustes → *Traducción*).
- **Responder**: selecciona el correo del cliente y pulsa `Ctrl+Alt+R`. Verás su mensaje traducido;
  escribe tu respuesta en español (valen notas sueltas) y pulsa **Ctrl+Enter**: se redacta en el idioma
  del cliente, con su saludo y despedida, y debajo tu **firma** (Ajustes → *Respuestas*). «Ver en español»
  te muestra qué dice. **Copiar** y la pegas en tu correo. Los botones de **respuestas rápidas** («Confirmar envío»,
  «Pedir datos»…, o Alt+1…Alt+5) escriben las notas por ti; los `…` son huecos a rellenar (editables en Ajustes → *Respuestas*).

Lo que tenías en el portapapeles se restaura después.

## Ajustes (doble clic en el icono)
- **Proveedor**: cada uno guarda su propia API key cifrada (DPAPI) en `%APPDATA%\CorrectorTexto\settings.json`.
- **Respaldo**: si el principal falla (sin internet, límite gratuito…), se prueban los marcados, en orden.
- **Atajos y menú**: atajos, vista previa, protección de HTML, inicio con Windows, actualizaciones automáticas.
- **Traducción**: tu idioma e idiomas rápidos.
- **Respuestas**: tu firma para las respuestas a clientes.
- **Glosario**: términos con traducción fija por idioma (p. ej. «molde» → «mould» / «moule»). Se usan al
  traducir y al responder, en los dos sentidos.
- **Aplicaciones**: reglas por programa o título de ventana: **Excluir** (no se copia ni se envía nada;
  p. ej. gestores de contraseñas) o tono **formal / cercano / neutro** (p. ej. formal en Outlook, cercano en WhatsApp).
- **Acciones propias**: instrucciones a tu medida, con atajo opcional.
- **Diccionario**: palabras o marcas que nunca se cambian ni se traducen.

**Exportar / Importar configuración** (abajo en Ajustes): pasa a tus compañeros las reglas, el diccionario,
el glosario, las acciones propias y los idiomas. El archivo **nunca** incluye API keys, proveedores,
atajos, firma ni historial; al importar se combina con lo que ya tengan.

**Historial…** (menú del icono): las últimas 50 correcciones, traducciones y respuestas con su original,
para copiarlas de nuevo. Solo se guarda en tu PC y se puede desactivar o borrar.

**Uso…** (menú del icono) muestra las peticiones de hoy y del mes por proveedor, fallos, tokens, el límite
gratuito restante cuando el proveedor lo informa (p. ej. Groq) y el coste estimado de Claude.
Avisa cuando queda menos del 10 % del límite.

Las **notificaciones** de Windows llevan botones cuando hay algo que hacer: *Actualizar ahora*, *Abrir Ajustes*
(clave no válida), *Ver uso* (límite gratuito) o *Ver detalles* (errores).

## HTML
Si la selección es código HTML (fichas de producto, plantillas, bloques de Connectif…), solo se
corrige el texto visible. Etiquetas, atributos, CSS, JavaScript, comentarios y entidades no se tocan.
Si una IA altera el código, ese resultado se descarta y se prueba el siguiente proveedor.

## Privacidad
- El texto seleccionado se envía solo al proveedor elegido (y a los de respaldo si falla).
- Las API keys, ajustes y contadores se guardan únicamente en tu PC.
- Las actualizaciones se comprueban en la API pública de GitHub; el instalador se descarga solo de este
  repositorio y se verifica su SHA-256 antes de ejecutarlo.

## Desarrollo
Requiere .NET 8 SDK. Para probar en local: `dotnet run`.

### Publicar una versión nueva
Requiere [Inno Setup 6](https://jrsoftware.org/isinfo.php) y [GitHub CLI](https://cli.github.com/).

```powershell
# 1. Sube <Version> en CorrectorTexto.csproj (p. ej. 1.6.1)
# 2. Genera el instalador autocontenido y su huella SHA-256 en .\artifacts\
.\build-release.ps1
# 3. Publica la release (la app instalada la detecta sola)
gh release create v1.6.1 artifacts\CorrectorTexto-Setup-1.6.1.exe artifacts\CorrectorTexto-Setup-1.6.1.exe.sha256 --title "v1.6.1" --notes "Cambios…"
```

## Notas
- Las aplicaciones ejecutadas **como administrador** no aceptan teclas simuladas desde una app normal
  (limitación de Windows); para usarlo ahí, ejecuta también CorrectorTexto como administrador.
- Si tras el menú o la vista previa no se puede volver a la ventana original, el resultado no se pega
  en otra ventana: se deja copiado para que lo pegues tú.
