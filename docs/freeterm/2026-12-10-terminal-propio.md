# Terminal propio de Freeterm — diseño

Fecha: 2026-12-10. Estado: en construcción, por partes.

## Por qué

Con PuTTY incrustado el texto lo pinta PuTTY: Freeterm no lo ve, así que no puede colorear
palabras de la salida ni cambiar el tamaño de la letra con Ctrl + rueda. Con un terminal
propio, Freeterm hace la conexión SSH y dibuja cada carácter.

## Enfoque

Un **tipo de terminal nuevo, elegido por sesión**. La propiedad `TerminalBackend` que ya tiene
cada sesión (heredada de mRemoteNG: PuTTY o Windows Terminal) gana un tercer valor,
`Freeterm`. Solo sesiones SSH2. Desde el 2026-12-10 es el valor habitual de las sesiones SSH;
ver `2026-12-10-reconexion-y-terminal-por-defecto.md`.

Piezas, todas en `mRemoteNG/Freeterm/Terminal` (lógica, con pruebas) y
`mRemoteNG/UI/Freeterm/Terminal` (ventana):

| Pieza | Qué hace |
|---|---|
| `TerminalScreen` | La rejilla de celdas (carácter, colores, atributos), el cursor, la región de desplazamiento, la pantalla alternativa y el historial. |
| `AnsiParser` | Convierte los bytes del servidor (UTF-8 y secuencias de escape tipo xterm) en operaciones sobre la pantalla. |
| `KeyEncoder` | Convierte teclas en lo que espera el servidor (flechas, F1–F12, Ctrl + letra, Alt…). |
| `OutputHighlighter` | Resaltado de la salida: busca palabras y patrones en cada línea y devuelve tramos con color. |
| `SshTerminalConnection` | Conexión SSH.NET con un canal de consola (`ShellStream`), usando `SshConnector`, el mismo código que el panel SFTP. |
| `TerminalControl` | El control que pinta la pantalla, recibe teclado y ratón, selección y portapapeles, rueda e historial, zoom. |
| `ProtocolFreetermSsh` | Encaja todo lo anterior como un protocolo más de la aplicación (pestaña, conectar, cerrar, redimensionar). |

Seguridad y red, **igual que el panel SFTP** porque se reutiliza `SshConnector`:
clave privada (`.pem`, OpenSSH), contraseña guardada, proxy SOCKS/HTTP de la sesión, y la
clave del servidor se recuerda la primera vez y se rechaza si cambia
(`sftp_known_hosts.txt`). La contraseña nunca se escribe en el registro.

El resaltado se aplica **al pintar**, solo a texto que el servidor envió sin color propio, y
nunca modifica lo que se copia. Se puede desactivar por completo en Configuración > Terminal.

## Entrega por partes

1. Conectar y escribir: pantalla, secuencias de escape, colores que envía el servidor,
   teclado, pegar, selección y copiar, historial con la rueda, cambio de tamaño.
2. Resaltado de la salida (error, warning, info, OK, True/False, direcciones IP y MAC).
3. Zoom con Ctrl + rueda (y Ctrl + 0 para volver al tamaño normal).

## Qué queda fuera por ahora

- Telnet, Rlogin, Raw, Serial y SSH1: siguen con PuTTY.
- Pasarela SSH (host de salto), claves privadas con contraseña, agente de claves (Pageant) y
  Kerberos/GSSAPI: tampoco los admite hoy el panel SFTP. Esas sesiones deben seguir con PuTTY.
- Reenvío X11 y túneles definidos en "Otras opciones SSH" de la sesión.
- Ejecutar un comando al conectar, MultiExec, macros y Dividir: están hechos para la ventana
  de PuTTY y no actúan sobre el terminal nuevo.
- Registro del terminal a archivo, tipos de letra y colores por sesión: el terminal nuevo usa
  los valores por defecto de Configuración > Terminal.
- Ratón dentro de programas (mc, htop con ratón), parpadeo, dobles anchos poco comunes,
  impresión y transferencia Zmodem.
- "Follow terminal folder" del panel de archivos: ahora es posible, pero no forma parte de
  este trabajo.
