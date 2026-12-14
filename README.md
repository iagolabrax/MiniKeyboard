<p align="center"><img src="docs/icono.png" width="128" alt="Icono de Mini Keyboard"></p>

<h1 align="center">Mini Keyboard</h1>

<p align="center">Configurador libre para los mini teclados de macros USB <code>1189:88xx</code> (12 teclas y 2 ruedas), en español.<br>
Sustituye al programa que viene con el teclado («MINI KeyBoard.exe»), que a veces no guarda los cambios y se cuelga.</p>

![Captura de Mini Keyboard](docs/captura.png)

## Descarga

En [**Releases**](../../releases) tienes dos versiones:

- **Instalador** (`MiniKeyboard-Instalador-x.y.z.exe`): se instala solo para tu usuario y no pide permisos de administrador.
- **Portable** (`MiniKeyboard-Portable-x.y.z.zip`): lo descomprimes y lo abres. Guarda los perfiles en una carpeta `Datos` junto al programa, así que te lo puedes llevar en un pendrive.

Necesitas Windows 7 o posterior con .NET Framework 4 (Windows 10 y 11 ya lo traen).

> Windows puede avisar con «Windows protegió su PC», porque el programa no está firmado. Pulsa **Más información → Ejecutar de todas formas**.

## Qué hace

- **Dibujo del teclado visto desde arriba.** Pinchas una tecla, el centro de una rueda o sus flechas de giro, y eliges qué hace. Se puede ver con las ruedas a la derecha o en recto (ruedas arriba).
- **Qué se puede asignar a cada tecla:**
  - Teclas y combinaciones (Ctrl + C, Alt + Tab…) y macros de hasta 18 pulsaciones, con pausa entre ellas.
  - Multimedia y acciones de ratón.
  - Una combinación pulsándola directamente en tu teclado («Grabar desde mi teclado»).
- **Acciones del PC:** abrir un programa, una carpeta o una web, ir al escritorio (también desde juegos a pantalla completa), y subir, bajar o silenciar el volumen de **una sola aplicación** (Spotify, Discord…). Funcionan así:
  - El teclado envía F13–F24.
  - Mini Keyboard se queda junto al reloj y hace la acción.
- **Perfiles:**
  - Crea, duplica y renombra perfiles; el que elijas se carga en el teclado.
  - Exporta e importa perfiles (`.mkperfil`) para tener copia o compartirlos.
- **Modo prueba:** pulsas una tecla física y te dice qué ha llegado al PC y a qué tecla del perfil corresponde.
- **Temas:** RGB, Cyberpunk, Tóxico, Fuego, Ártico, Synthwave y Sobrio.
- **Un solo `.exe`**, sin DLLs.

## Teclados compatibles

Mini teclados con chip CH57x y fabricante USB `1189`. En Windows lo ves en Administrador de dispositivos → *Detalles → Id. de hardware*.

| PID | Protocolo | Estado |
|---|---|---|
| `8840` | FE (hasta 18 pulsaciones por tecla) | En uso: 12 teclas y 2 ruedas |
| `8830`–`8834`, `8810` | FE | Según el programa original; sin probar |
| `8890` | antiguo (hasta 5 pulsaciones) | Según el programa original; sin probar |

Si lo pruebas con otro modelo, abre una *issue* y cuéntanos cómo va.

## Compilar

**En Windows** (con el [SDK de .NET](https://dotnet.microsoft.com/download)):

```
dotnet build -c Release
```

**En Linux** (necesita el SDK de .NET y `mono-devel` para las referencias de .NET 4.0):

```
./build.sh                          # crea out/MiniKeyboard.exe
makensis installer/MiniKeyboard.nsi # crea el instalador (paquete nsis)
python3 art/make_icon.py            # regenera el icono (necesita Pillow)
```

Las pruebas del protocolo están en `tests/ProtocolTest.cs`.

## Cómo funciona por dentro

En [docs/PROTOCOLO.md](docs/PROTOCOLO.md) explicamos los paquetes USB que se envían al teclado y los fallos del programa original que se corrigieron.

## Créditos

- Los bytes que se envían siguen los del programa original del fabricante, con sus fallos corregidos.
- La secuencia para fijar los cambios en la memoria (`AA AA / FD FE FF / AA AA`) y la comprobación cruzada del protocolo vienen de [ch57x-keyboard-tool](https://github.com/kriomant/ch57x-keyboard-tool).
- Proyecto no oficial, sin relación con el fabricante del teclado. Licencia MIT.
