# Pasanaku Digital — Sistema Web de Ahorro y Crédito Rotativo

> **Asignatura:** Programación II (`PRO-212`) — Universidad Franz Tamayo (UNIFRANZ), Sede Cochabamba  
> **Semestre:** 02/2026  
> **Versión:** `v1.0.0-rc.1` (Release Candidate 1 para el Quality Assurance Day del 07/12/2026)  
> **Descarga:** [Releases](https://github.com/sebastianzq3/PR2-2026-PasanakuDigital/releases)

---

## 1. Descripción y Propósito del Sistema
**Pasanaku Digital** es una aplicación web Full-Stack diseñada para digitalizar, transparentar y automatizar la gestión del **Pasanaku**, el sistema tradicional boliviano de ahorro y crédito rotativo grupal. 

El propósito del sistema es reemplazar los registros manuales en cuadernos o grupos de mensajería por una plataforma centralizada donde el organizador y los participantes puedan verificar en tiempo real quién ya aportó su cuota en el ciclo actual, cuánto dinero se ha recaudado para el pozo y a qué participante le corresponde recibir el monto total según su turno asignado.

---

## 2. Problema que Resuelve y Usuarios Objetivo
### Problema Identificado
En los pasanakus tradicionales gestionados de forma informal suelen presentarse:
1. **Falta de transparencia:** Los miembros no siempre conocen quiénes están al día con sus aportes semanales, quincenales o mensuales.
2. **Errores de control en cambios de turno:** Confusiones sobre qué participante ya cobró su pozo en ciclos pasados y a quién le corresponde el turno vigente.
3. **Riesgo de cobros duplicados o cierres incompletos:** Entregar el pozo antes de que el 100% de los participantes haya completado su cuota del ciclo.

### Usuarios Objetivo
* **Organizadores / Líderes de Pasanaku:** Personas encargadas de crear el grupo, definir el monto de la cuota, la frecuencia, el orden de los turnos y registrar los pagos recibidos.
* **Participantes (Ahorristas):** Grupos de amigos, familias, compañeros de universidad o comerciantes que participan en juegos de ahorro rotativo en Bolivia.

---

## 3. Integrantes y Responsabilidades

| Integrante | Rol Principal | Responsabilidades |
| :--- | :--- | :--- |
| **Sebastián Zubieta Quiroga** | Full-Stack Developer & Arquitecto de BD | Diseño del modelo 3FN en SQL Server, desarrollo de la Web API en C# con ADO.NET (`Microsoft.Data.SqlClient`), frontend Vanilla JS e integración JWT. |
| **Kristofer Lara Solares** | Especialista en Documentación y QA | Redacción de manuales de uso (concepto del Pasanaku), estructuración de los documentos Markdown y pruebas funcionales de la interfaz. |
| **Fabiana Darlene Zurita Delgado** | Gestora de Repositorio (GitHub) | Estandarización de carpetas en GitHub, revisión de cumplimiento de rúbrica UNIFRANZ y configuración de archivos raíz (gitignore, plantillas). |

*(Ver detalle completo en [`docs/equipo/integrantes-y-roles.md`](docs/equipo/integrantes-y-roles.md) y [`docs/equipo/acuerdos-de-trabajo.md`](docs/equipo/acuerdos-de-trabajo.md)).*

---

## 4. Funcionalidades Principales
* **Autenticación Segura con JWT:** Inicio y cierre de sesión validado contra SQL Server mediante JSON Web Tokens (`Bearer Token`). Contraseñas almacenadas con **BCrypt** y bloqueo temporal de IP tras 5 intentos fallidos.
* **Gestión de Participantes:** Registro de nuevos usuarios con validación de correo único en base de datos.
* **Creación Transaccional de Grupos de Pasanaku:** Definición de nombre, cuota en Bolivianos (`Bs.`), frecuencia (`Semanal`, `Quincenal`, `Mensual`), fecha de inicio y asignación ordenada de turnos (`Turno #1`, `Turno #2`, etc.).
* **Dashboard Financiero en Tiempo Real:** Visualización del turno actual, cuota individual, pozo total (`MontoCuota * TotalMiembros`), barra de progreso de recaudación y tarjeta destacada del receptor del turno.
* **Control de Pagos por Ciclo:** Registro de aportes individuales protegido por restricciones SQL para impedir pagos duplicados en el mismo ciclo.
* **Gestión del Pasanaku (CRUD):** editar nombre/cuota/frecuencia (antes del primer pago) y cancelar el grupo (baja lógica).
* **Historial y anulación de pagos:** el organizador anula un pago erróneo del turno en curso indicando el motivo.
* **Perfil de usuario:** editar datos, cambiar contraseña y dar de baja la cuenta.
* **Comprobantes:** adjuntar imagen o PDF (`.jpg`, `.png`, `.pdf`) al registrar un pago.
* **Avisos por Telegram:** cada participante conecta su cuenta desde *Mi perfil* y recibe un mensaje cuando empieza su turno de pago, un día antes del vencimiento, el día que vence y si se atrasa (una sola vez por turno). El organizador puede enviar un recordatorio inmediato a quienes deben la cuota.
* **Ejecución en red local:** un solo equipo ejecuta la API y la página; el resto entra desde el navegador con `http://<IP>:5200`.
* **Entrega de Pozo y Avance Automático de Turno:** Bloqueo preventivo que solo habilita el cierre de turno cuando el 100% de los miembros ha pagado su cuota, avanzando al siguiente ciclo o finalizando el Pasanaku mediante transacciones ACID.

---

## 5. Tecnologías

| Capa | Tecnología |
| :--- | :--- |
| **Frontend** | HTML5, CSS3, Vanilla JavaScript (`fetch`), servido por la propia API |
| **Backend** | C# — ASP.NET Core Web API (`.NET 10`) |
| **Acceso a datos** | ADO.NET con `Microsoft.Data.SqlClient` (sin Entity Framework) |
| **Seguridad** | JWT (HMAC-SHA256), BCrypt, bloqueo de IP tras 5 intentos |
| **Base de datos** | Microsoft SQL Server (Express 2019 o posterior), modelo en 3FN |
| **CI/CD** | GitHub Actions: pruebas en cada push y Release automática al subir una etiqueta `v*` |

---

## 6. Instalación y ejecución (guía para QA)

### Requisitos
| Para... | Necesitas |
| :--- | :--- |
| Usar el paquete de la Release (recomendado) | Windows 10/11 x64, **SQL Server Express** con la instancia `.\SQLEXPRESS` y `sqlcmd` (incluido con SQL Server / SSMS). **No** hace falta instalar .NET. |
| Ejecutar desde el código | Lo anterior + **SDK de .NET 10** |
| Entrar desde otro equipo de la red | Solo un navegador moderno |

### Opción A — Paquete de la Release (sin compilar)
1. Descarga `PasanakuDigital_v1.0.0-rc.1_win-x64.zip` desde [Releases](https://github.com/sebastianzq3/PR2-2026-PasanakuDigital/releases) y descomprímelo.
2. Abre PowerShell en la carpeta `PasanakuDigital` y ejecuta:
   ```powershell
   powershell -ExecutionPolicy Bypass -File .\iniciar.ps1 -InicializarBD
   ```
   `-InicializarBD` crea la base `PasanakuDB` y los datos de prueba. Es seguro repetirlo: si la base ya existe no borra nada. Las siguientes veces basta con `.\iniciar.ps1`.
3. Abre **http://localhost:5200** e inicia sesión con un usuario de prueba (ver abajo).

### Opción B — Desde el código fuente
```powershell
git clone https://github.com/sebastianzq3/PR2-2026-PasanakuDigital.git
```
```powershell
cd PR2-2026-PasanakuDigital
```
```powershell
powershell -ExecutionPolicy Bypass -File .\iniciar.ps1 -InicializarBD
```
El script compila y ejecuta la API con `dotnet run` y sirve la página desde `src/PasanakuFrontend`. Abre **http://localhost:5200**.

Parámetros útiles de `iniciar.ps1`:

| Parámetro | Uso | Predeterminado |
| :--- | :--- | :--- |
| `-Instancia` | Otra instancia de SQL Server, p. ej. `"localhost"` | `.\SQLEXPRESS` |
| `-Puerto` | Otro puerto si el 5200 está ocupado | `5200` |
| `-CadenaConexion` | Cadena completa (p. ej. con usuario SQL) | Autenticación de Windows |

La clave JWT se genera al azar en cada arranque (por eso, al reiniciar la API hay que volver a iniciar sesión). No hay contraseñas ni claves en el repositorio.

### Ejecución en red local (varios equipos)
1. En el equipo servidor ejecuta `iniciar.ps1`. La consola muestra las direcciones, por ejemplo `http://192.168.1.13:5200`.
2. Si Windows lo pide, permite el acceso en **redes privadas**, o abre el puerto en PowerShell **como administrador**:
   ```powershell
   New-NetFirewallRule -DisplayName "Pasanaku 5200" -Direction Inbound -Protocol TCP -LocalPort 5200 -Action Allow -Profile Private
   ```
3. En los demás equipos (PC o celular en la misma red) abre esa dirección en el navegador. No necesitan instalar nada.
4. Comprobación rápida: `http://<IP>:5200/api/salud` debe responder `{"estado":"ok", ... "baseDeDatos":"conectada"}`.

### Usuarios y datos de prueba
Todos tienen la contraseña **`123456`** (solo datos de demostración; en la base se guarda el hash BCrypt).

| Correo | Rol en el grupo demo |
| :--- | :--- |
| `valeria@pasanaku.bo` | **Organizadora** del grupo «Pasanaku Amigos y Tecnología» (turno 1) |
| `carlos@pasanaku.bo` | Participante (turno 2) |
| `camila@pasanaku.bo` | Participante, **receptora del turno actual** (turno 3) |
| `diego@pasanaku.bo` | Participante (turno 4) |
| `lucia@pasanaku.bo` | Participante (turno 5) |

El grupo demo es **semanal, cuota Bs. 500, 5 miembros, turno 3 en curso**. También puedes registrar cuentas nuevas desde la pantalla de inicio.

### Pruebas automatizadas
```powershell
dotnet test src/PasanakuAPI/PasanakuAPI.sln
```
36 pruebas unitarias (xUnit). GitHub Actions las ejecuta en cada push.

### Otros scripts de base de datos
| Situación | Script |
| :--- | :--- |
| Base de la versión 1 (contraseñas en texto plano) | `database/03_migracion_v2.sql` (conserva los datos) |
| Servidor: usuario SQL de mínimo privilegio | `database/04_usuario_api.sql` |
| Copias de seguridad | `database/05_backup.sql` |
| Avisos por Telegram (base existente) | `database/06_telegram.sql` (idempotente; `iniciar.ps1 -InicializarBD` ya lo ejecuta) |

### Avisos por Telegram (opcional)
1. En Telegram, habla con **@BotFather**, envía `/newbot` y copia el token.
2. Configura el token **fuera del repositorio**:
   * Desde el código: `dotnet user-secrets set "Telegram:BotToken" "<token>"` dentro de `src/PasanakuAPI/PasanakuASPNET`.
   * Con el script: `.\iniciar.ps1 -TelegramToken "<token>"` (o la variable de entorno `Telegram__BotToken`).
3. Cada participante abre **Mi perfil → Conectar Telegram** y pulsa *Iniciar* en el bot. Comandos del bot: `/pendientes`, `/desvincular`.

La fecha límite de cada turno es la fecha de inicio más 1 semana, 2 semanas o 1 mes por turno según la frecuencia. Los avisos automáticos se envían entre las 8:00 y las 21:00 (sección `Telegram` de `appsettings.json`). Sin token la aplicación funciona igual y los avisos quedan desactivados.

### Roles y permisos
* **Organizador** (quien crea el Pasanaku): edita o cancela el grupo, registra el pago de cualquier miembro, anula pagos erróneos del turno en curso y entrega el pozo.
* **Participante**: ve solo los grupos donde participa y registra únicamente su propio pago.
* **Cualquier usuario**: edita su perfil, cambia su contraseña y puede dar de baja su cuenta (si no está en un Pasanaku activo).

### Guion sugerido para QA
1. Inicia sesión como `valeria@pasanaku.bo`: el turno 3 tiene 2 de 5 pagos.
2. Registra los pagos pendientes (con o sin comprobante). Prueba pagar dos veces al mismo miembro: debe rechazarlo.
3. Pulsa **Entregar Pozo y Cerrar Turno**: avanza al turno 4.
4. Abre **Historial de pagos** y anula un pago del turno en curso indicando el motivo.
5. Entra en otra pestaña privada como `diego@pasanaku.bo`: solo puede pagar su propia cuota y no puede cerrar el turno.
6. Crea un Pasanaku nuevo con **+ Crear Pasanaku**, sortea los turnos, edítalo y cancélalo.
7. En **Mi Perfil** cambia datos y contraseña; cierra sesión y vuelve a entrar.
8. Reinicia la API: los datos y el turno se conservan (persistencia en SQL Server).

---

## 7. Errores y limitaciones conocidas

Los problemas abiertos se registran en [Issues](https://github.com/sebastianzq3/PR2-2026-PasanakuDigital/issues).

* En red local la aplicación usa **HTTP sin cifrar**; para internet debe publicarse detrás de HTTPS (IIS o Nginx).
* La clave JWT es aleatoria por arranque: **reiniciar la API cierra todas las sesiones**.
* No hay recuperación de contraseña por correo ni notificaciones de pago.
* Los comprobantes se guardan en disco (`wwwroot/comprobantes`), no en la base; no se incluyen en `05_backup.sql`.
* El bloqueo por intentos fallidos se guarda en memoria: se reinicia con la API y es por IP (equipos detrás del mismo router comparten contador).
* No se puede quitar a un miembro de un Pasanaku en curso (rompería el orden de turnos).
* Una clave JWT antigua quedó en el historial de Git; ya no se usa en ninguna configuración.
* El paquete solo se publica para Windows x64; la API es multiplataforma pero no se ha probado en Linux.
* La interfaz no tiene pruebas automatizadas; se prueba manualmente con el guion anterior.

---

## 8. Estructura del repositorio y documentación

```text
PR2-2026-PasanakuDigital/
├── README.md
├── CHANGELOG.md
├── ENGINEERING_REVIEW.md
├── iniciar.ps1                  # Arranque local / red local (base de datos + API + página)
├── .github/workflows/release.yml  # CI y publicación de Releases
├── database/                    # 01_schema · 02_seed · 03_migracion_v2 · 04_usuario_api · 05_backup
├── docs/                        # Visión, requisitos, arquitectura, modelo de datos, manuales, planificación
│   └── releases/                # Notas de cada Release
└── src/
    ├── PasanakuAPI/
    │   ├── PasanakuAPI.sln
    │   ├── PasanakuASPNET/      # ASP.NET Core Web API
    │   └── PasanakuAPI.Tests/   # Pruebas unitarias (xUnit)
    └── PasanakuFrontend/        # index.html, style.css, app.js, config.js
```

* [Visión y Alcance del Producto](docs/vision-y-alcance.md)
* [Qué es el Pasanaku y Manual de Uso de la Plataforma](docs/manuales/guia-de-uso-y-pasanaku.md)
* [Especificación de Requisitos (RF y RNF)](docs/requisitos.md)
* [Arquitectura del Sistema y Decisiones Técnicas](docs/arquitectura.md)
* [Modelo de Datos en 3FN y Diccionario SQL](docs/modelo-de-datos.md)
* [Diagramas (Mermaid)](docs/diagramas/diagramas-arquitectura-y-bd.md)
* [Planificación, Hitos y Diagrama de Gantt](docs/planificacion/planificacion.md)
* [Seguimiento del Proyecto](docs/planificacion/seguimiento.md)
* [Engineering Review](ENGINEERING_REVIEW.md) · [Historial de cambios](CHANGELOG.md)
