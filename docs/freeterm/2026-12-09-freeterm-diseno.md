# Freeterm — diseño

Fecha: 2026-12-09 · Estado: aprobado

## Intención
Programa personal (como mucho, distribución gratuita) con las mismas funciones que MobaXterm,
construido de forma legal: fork de mRemoteNG (GPL) + componentes libres + código propio.
No se copia código de Mobatek. MobaXterm se estudió solo de forma estática (cadenas, nombres de
formularios, contenido de paquetes) para obtener la lista de funciones.

## Objetivos / no objetivos
- Objetivo: paridad funcional con MobaXterm 26.1 por fases, cada fase utilizable.
- No objetivo (por ahora): macros gráficas con ratón, servidor NFS, Mosh, AWS S3, juegos.
- Anti-objetivo: reutilizar binarios, iconos, textos o formatos cifrados propietarios de MobaXterm;
  tocar su sistema de licencias.

## Restricciones
- Solo Windows. C#, .NET 11, WinForms (lo que ya usa mRemoteNG).
- Licencia GPL versión 2 (COPYING.txt).
- Componentes GPL externos (VcXsrv, MSYS2/Cygwin, TurboVNC) se entregan como programas separados.
- Compilación en GitHub Actions; no se compila en local.

## Enfoques considerados
1. Carcasa nativa propia desde cero: máxima libertad, mucho trabajo repetido.
2. Aplicación web empaquetada (Tauri/Electron + xterm.js): portable, pero X11/RDP/VNC incrustados muy difíciles.
3. Fork de un proyecto libre: arranque rápido, se hereda arquitectura y licencia.
**Elegido: mezcla de 1 y 3** — fork de mRemoteNG (ya incrusta PuTTY, RDP y VNC en pestañas, tiene
árbol de sesiones y credenciales, e incluye SSH.NET y WebView2) más módulos nativos propios.
Se descartó 1Remote (WPF, GPL-3.0) por tener menos base hecha.

## Mapa funcional de MobaXterm 26.1 (observado)
| Bloque | Funciones | Base libre |
|---|---|---|
| Sesiones | SSH, Telnet, Rsh, Rlogin, XDMCP, RDP, VNC, FTP, SFTP, Serial, File, Shell, Browser, Mosh, AWS S3, WSL | mRemoteNG + propio |
| Terminal/SSH | derivado de PuTTY (MoTTY) + OpenSSH | PuTTY, SSH.NET |
| X11 | Xorg/XWin de Cygwin; gestores dwm, fvwm, jwm, twm | VcXsrv |
| Entorno local | Cygwin + BusyBox + Toybox, bash, zsh, vim, git | MSYS2 / WSL |
| VNC | cliente RFB 3.3–5.0 propio + TurboVNC | VncSharpCore, TurboVNC |
| RDP | redirección de discos, impresoras, puertos, tarjeta, pasarela (motor sin confirmar) | control RDP de Microsoft |
| Transferencia | panel SFTP lateral, FTP, SCP, edición remota, chmod | SSH.NET |
| Túneles | gestor gráfico de reenvío de puertos | SSH.NET |
| Servidores | TFTP, FTP, HTTP, SSH/SFTP, Telnet, NFS, VNC, Cron, Iperf | propios / externos |
| Herramientas | editor, diff de archivos y carpetas, visor de imágenes, keygen, agente SSH, escáner de red y puertos, puertos abiertos, captura de paquetes, Wake on LAN, procesos, hardware | propio |
| Automatización | MultiExec, macros de terminal, macros gráficas, atajos globales | propio |
| Gestión | marcadores en carpetas, sesiones compartidas, importación PuTTY/PuTTYCM/SuperPuTTY/CSV, contraseña maestra, pestañas separables, temas | mRemoteNG |
| Línea de comandos | ~140 opciones (-newtab, -bookmark, -exec, -runmacro, -openfolder, -exitwhendone…) | propio |
| Navegador | pestaña WebView2 | mRemoteNG |

Incógnitas: motor RDP real, cómo incrusta ventanas externas, formato de línea de sesión.

## Fases
1. Base: fork, renombrado a Freeterm, iconos propios, compilación en GitHub Actions.
2. Panel SFTP lateral en sesiones SSH (navegar, subir, bajar, arrastrar, editar y guardar).
3. X11 automático: arrancar VcXsrv y activar reenvío X11 en cada SSH.
4. Terminal local: PowerShell, WSL, MSYS2.
5. Gestor de túneles SSH y MultiExec.
6. Macros de terminal, importador de sesiones de MobaXterm, línea de comandos.
7. Herramientas de red y servidores embebidos.

## A decidir por quien construya
Estructura interna de cada módulo, pruebas, y cómo se empaquetan los componentes externos.
