# Reconexión con R y terminal propio por defecto — diseño corto

Fecha: 2026-12-10. Aprobado por Sergio en el chat ("Probemos").

## Por qué

- El zoom con Ctrl + rueda solo existe en el terminal propio, y había que activarlo sesión por
  sesión. Las sesiones de Sergio seguían todas en PuTTY (comprobado en su `confCons.xml`:
  `TerminalBackend="PuttyNg"` en todas), así que el zoom "no funcionaba".
- Al cortarse una conexión no había forma rápida de volver a entrar. MobaXterm ofrece
  "pulsa R para reiniciar la sesión".

## Caminos considerados

1. **Terminal propio por defecto en SSH, con vuelta automática a PuTTY** cuando la sesión
   necesita algo que el terminal propio no hace. Elegido: da zoom y colores en todas las
   sesiones sin tocar PuTTY.
2. Zoom sobre PuTTY automatizando su diálogo de fuente. Descartado: frágil y ya falló una vez.
3. Dejar el terminal propio como opción y solo avisar. Descartado: no resuelve la queja.

## Qué se hace

**Terminal por defecto**
- Las sesiones SSH nuevas (diálogo de sesión e importador de MobaXterm) nacen con el terminal
  propio. La casilla del diálogo sirve para volver a PuTTY en una sesión concreta.
- Una sola vez (`OwnTerminalAdopted` en `freeterm_settings.json`), las sesiones SSH guardadas
  que usaban PuTTY pasan al terminal propio.
- `OwnTerminalSupport.Obstacle` decide al conectar. Siguen abriendo en PuTTY, solas, las
  sesiones con: pasarela SSH, comando al conectar, reenvío X11 u otras opciones SSH, una sesión
  de PuTTY ajena a Freeterm, o clave privada con contraseña.

**Reconexión**
- Terminal propio: si la conexión se corta o no llega a abrirse, la pestaña queda con el motivo y
  "Sesión detenida. Pulsa R para reconectar o Intro para cerrar la pestaña." R conecta de nuevo
  en la misma pestaña y conserva el texto anterior. Un `exit` normal sigue cerrando la pestaña.
- PuTTY: cuando PuTTY deja la ventana "(inactive)", Freeterm muestra una franja bajo el terminal
  con el mismo texto y dos botones. R (o el botón) cierra la pestaña y abre la sesión otra vez en
  el mismo sitio; Intro la cierra.

## Qué no entra

- Reconexión automática sin pulsar nada.
- Macros, MultiExec, Dividir y registro a archivo en el terminal propio: siguen pendientes.

## Cómo se comprueba

Pruebas unitarias (`FreetermOwnTerminalDefaultTests`) y la prueba de interfaz, que corta todas las
conexiones SSH del servidor de pruebas y reconecta con R en ambos terminales (capturas 50 a 53).
