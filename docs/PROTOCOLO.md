# Protocolo USB

Notas técnicas para quien quiera entender o ampliar el programa.

## Conexión

- Fabricante USB `0x1189`.
- Cada modelo usa su propia interfaz de configuración:
  - `8890`: `mi_01`.
  - `8840`, `8830`–`8834` y `8810`: `mi_00`.
- Se escribe con informes HID de salida. El ID de informe se prueba en el orden 3 → 0 → 2, como hacía el programa original. En la práctica es 3.
- Cada escritura se espera con un tiempo límite y se comprueba. Si un paquete falla, se reintenta una vez y, si vuelve a fallar, se avisa.

## Códigos de cada posición

| Posición | Código |
|---|---|
| Teclas 1–12 | 1–12 |
| Rueda *n* (0, 1, 2), acción *a* (0 = girar izquierda, 1 = pulsar, 2 = girar derecha) | `13 + 3n + a` |
| En el modelo `8840`, las ruedas empiezan en 16 | `16 + 3n + a` |

## Protocolo FE (8840, 883x, 8810)

Hay un paquete por tecla:

```
FE  tecla  capa  tipo  retardo_lo retardo_hi  00 00 00  n  mod1 tecla1  mod2 tecla2 …
```

- `capa`: 1–3. Este programa siempre usa la 1.
- `tipo`:
  - `1`: teclas.
  - `2`: multimedia.
  - `3`: ratón.
  - `5`: pausa entre pulsaciones. Va en un paquete aparte, con el retardo en milisegundos.
- `n`: número de pulsaciones.
- `modN`: bits de los modificadores. `01` Ctrl, `02` Shift, `04` Alt, `08` Win; `10`, `20`, `40` y `80` son los de la derecha.
- `teclaN`: código de tecla USB HID (por ejemplo, 4 = A y 104–115 = F13–F24).

Después de cada tecla se envía `AA AA`, `FD FE FF` y `AA AA` para que quede guardada.

## Protocolo antiguo (8890)

```
A1 capa                                    ← selecciona la capa
tecla (capa<<4 | tipo) n i mod código      ← un paquete por pulsación, i = 0…n (máx. 5)
AA AA                                      ← guardar
```

## Multimedia

Se usan códigos *consumer* estándar:

| Acción | Código |
|---|---|
| Reproducir/Pausa | `CD` |
| Anterior | `B6` |
| Siguiente | `B5` |
| Silenciar | `E2` |
| Subir volumen | `E9` |
| Bajar volumen | `EA` |

En el `8840` van en el primer byte de datos.

## Fallos del programa original que se corrigieron

- Un temporizador de 30 ms comprobaba el USB en otro hilo y se cruzaba con el envío. Por eso a veces no se guardaba y daba un error al cerrar.
- No comprobaba si los paquetes llegaban: decía «Download success» igualmente.
- Al cambiar de tecla, de pestaña o de capa, borraba lo que estabas preparando.
- Con más de unas 30 pulsaciones desbordaba el búfer y se colgaba.
- El recuento de pulsaciones del protocolo FE comprobaba dos veces el mismo byte y podía perder la pulsación 14.
- El retardo de una tecla se colaba en el envío de las siguientes.
