# Lo que se guarda

Aquí está lo que ya no forma parte de Chispas Mentales. El juego y la app no usan nada de esta carpeta: se puede leer, copiar o ignorar sin romper nada.

| Carpeta | Qué es | Estado |
|---|---|---|
| `backend/` | El servidor de la primera versión: cuentas, partidas, ligas, duelos y pagos, en ASP.NET Core 10. | Compila y pasa sus pruebas (`dotnet test legacy/backend`). Sirve de base si un día hace falta un servidor propio. |
| `tools/` | Los guiones que hacían las imágenes de esa versión. | Solo los usaba el servidor. |
| `jmo/` | Los proyectos de 2019 y 2020, de antes de Chispas Mentales: la web (`Jmo.web`, .NET Core 3.1), la app (`Jmo.XfApp`, Xamarin.Forms), lo que compartían y sus requisitos. | Archivo de consulta: no compila con las herramientas de hoy. |

## Para quien retome algo de aquí

- Lo que vuelva a usarse se copia a su propia carpeta, fuera de `legacy/`. Lo que quede aquí no se arregla ni se traduce mientras nadie lo use.
- El código nuevo va en inglés; lo que ve el jugador, en español.
- Este repositorio es público. Aquí no se agregan claves, datos ni fotos de personas, ni dibujos o sonidos de otros autores.
