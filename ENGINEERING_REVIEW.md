# ENGINEERING REVIEW — Pasanaku Digital

> **Jornada 01 — Engineering Review** · ABC: Software Engineering Bootcamp 2026 (Lanzamiento)  
> **Asignatura:** Programación II (`PRO-212`) — UNIFRANZ Cochabamba · Semestre 02/2026  
> **Fecha de la revisión:** 30/11/2026  
> **Proyecto:** Pasanaku Digital — Sistema web de ahorro y crédito rotativo (proyecto semestral, trabajo en equipo)  
> **Base revisada:** commit `df6164f` (rama `master`) + mejoras aplicadas el 30/11/2026 (ver [sección 4](#4-mejoras-implementadas-tras-la-revisión))

| Integrante | Rol |
| :--- | :--- |
| Sebastián Zubieta Quiroga | Full-Stack Developer & Arquitecto de BD |
| Kristofer Lara Solares | Documentación y QA |
| Fabiana Darlene Zurita Delgado | Gestión del repositorio (GitHub) |

---

## 0. Resumen del estado técnico

| Aspecto | Estado inicial (revisión) | Estado actual (tras las mejoras) |
| :--- | :--- | :--- |
| Arquitectura | Página web (HTML/CSS/Vanilla JS) → ASP.NET Core Web API (.NET 10) → SQL Server (ADO.NET puro) | Igual, con interfaz `IPasanakuRepository` entre controladores y datos |
| Funcionalidad | Login JWT, registro, creación de grupos con sorteo, dashboard, pagos con comprobante, avance de turno | + editar/cancelar Pasanaku, perfil, cambio de contraseña, baja de cuenta, historial de pagos y anulación controlada |
| Base de datos | 4 tablas 3FN, script único con rutas fijas | Esquema v2 con auditoría y bajas lógicas; 5 scripts (`schema`, `seed`, `migración`, `usuario API`, `backup`) |
| Seguridad | Contraseñas en texto plano, clave JWT en el repositorio, sin control de permisos por grupo | BCrypt, secretos fuera del repo, roles organizador/participante, CORS configurable, IP real con `ForwardedHeaders` |
| Concurrencia | Doble clic podía cerrar dos turnos | Bloqueo `UPDLOCK/HOLDLOCK` + control optimista (verificado) |
| Pruebas | Ninguna | 24 pruebas unitarias (xUnit) + 39 escenarios de punta a punta contra SQL Server |
| Despliegue | Solo local | Listo para VM: configuración por variables de entorno y `config.js` en el frontend |

---

## MISIÓN 01 — Technical Assessment

> Nota de contexto: Pasanaku Digital es una **aplicación web (página)**, no un videojuego ni una aplicación de escritorio. El punto 4 (Windows Forms) **no aplica**: su equivalente en este producto son los formularios HTML y sus eventos JavaScript, que sí están implementados.

### Fragmento 1 — Lógica de programación (variables, condicionales y ciclos)

**Ubicación:** [`Repositories/PasanakuRepository.cs`](src/PasanakuAPI/PasanakuASPNET/Repositories/PasanakuRepository.cs) — método `AvanzarSiguienteTurnoAsync`, líneas 794–869

```csharp
var info = await ObtenerInfoGrupoAsync(conn, tx, idGrupo, idUsuarioSesion, bloquear: true);
if (!info.EsOrganizador(idUsuarioSesion)) return ResultadoOperacion.SinPermiso(MsgSoloOrganizador);
if (info.Estado != "Activo")             return ResultadoOperacion.Invalido("El Pasanaku no se encuentra activo.");

int cicloActual = info.CicloActual;
// ... conteo de miembros y pagos vigentes del ciclo ...

if (pagosRealizados < totalMiembros)
    return ResultadoOperacion.Invalido($"Aún faltan {totalMiembros - pagosRealizados} pagos para cerrar este turno.");

bool esUltimoTurno = cicloActual >= totalMiembros;
string sqlGrupo = esUltimoTurno
    ? "UPDATE Grupos SET Estado = 'Finalizado' WHERE ID = @IdGrupo AND CicloActual = @Ciclo AND Estado = 'Activo';"
    : "UPDATE Grupos SET CicloActual = CicloActual + 1 WHERE ID = @IdGrupo AND CicloActual = @Ciclo AND Estado = 'Activo';";
```

**Qué hace:** usa variables de estado y condicionales para aplicar la regla central del negocio: solo el **organizador** puede cerrar el turno, y solo cuando **el 100 % de los miembros pagó**. En el último turno el Pasanaku pasa a `Finalizado`.  
**Por qué es importante:** evita entregar el pozo incompleto, que es justamente el problema principal de los pasanakus informales.

Ciclo complementario (frontend, [`src/PasanakuFrontend/app.js`](src/PasanakuFrontend/app.js) líneas 541–546): algoritmo **Fisher-Yates** para sortear los turnos de forma imparcial.

```javascript
function mezclarFisherYates(arreglo) {
    for (let i = arreglo.length - 1; i > 0; i--) {
        const j = Math.floor(Math.random() * (i + 1));
        [arreglo[i], arreglo[j]] = [arreglo[j], arreglo[i]];
    }
}
```

### Fragmento 2 — Arreglos y colecciones

**Ubicación:** [`Controllers/PasanakuController.cs`](src/PasanakuAPI/PasanakuASPNET/Controllers/PasanakuController.cs) línea 16 y [`Repositories/PasanakuRepository.cs`](src/PasanakuAPI/PasanakuASPNET/Repositories/PasanakuRepository.cs) líneas 605–625

```csharp
// Arreglo de extensiones permitidas para comprobantes
private static readonly string[] ExtensionesPermitidas = { ".jpg", ".jpeg", ".png", ".pdf" };

// List<T> llenada con un ciclo while desde el SqlDataReader
while (await reader.ReadAsync())
{
    bool yaPago = !reader.IsDBNull(5);
    dashboard.Miembros.Add(new MiembroEstadoDto { /* ... */ PagoCicloActual = yaPago });
}

// Operaciones LINQ sobre la colección
dashboard.TotalMiembros       = dashboard.Miembros.Count;
dashboard.MontoRecaudadoCiclo = dashboard.Miembros.Count(m => m.PagoCicloActual) * dashboard.MontoCuota;
dashboard.ReceptorActual      = dashboard.Miembros.FirstOrDefault(m => m.TurnoCobro == dashboard.CicloActual);
```

**Qué hace:** carga los miembros de un grupo en una `List<MiembroEstadoDto>` y, a partir de ella, calcula lo recaudado en el ciclo y quién recibe el pozo. El arreglo `string[]` valida el tipo de archivo del comprobante.  
**Por qué es importante:** todo el dashboard financiero (pozo, progreso, receptor) se deriva de esta colección. También se usan `List<int> IdsUsuariosOrdenados` (orden de turnos, validado con `Distinct()` para impedir turnos duplicados) y `ConcurrentDictionary<string, IpAttemptInfo>` en `IpRateLimitService` (protección contra fuerza bruta).

### Fragmento 3 — Programación orientada a objetos

**Ubicación:** [`Repositories/IPasanakuRepository.cs`](src/PasanakuAPI/PasanakuASPNET/Repositories/IPasanakuRepository.cs), [`Repositories/PasanakuRepository.cs`](src/PasanakuAPI/PasanakuASPNET/Repositories/PasanakuRepository.cs) línea 8, [`Models/PasanakuModels.cs`](src/PasanakuAPI/PasanakuASPNET/Models/PasanakuModels.cs) líneas 144–166, [`Program.cs`](src/PasanakuAPI/PasanakuASPNET/Program.cs) líneas 35–38

```csharp
public interface IPasanakuRepository                       // Abstracción
{
    Task<ResultadoOperacion> AvanzarSiguienteTurnoAsync(int idGrupo, int idUsuarioSesion);
    // ...
}

public class PasanakuRepository : IPasanakuRepository     // Implementación concreta
{
    private readonly string _connectionString;             // Encapsulamiento
    // ...
}

public class DashboardGrupoDto
{
    public decimal PozoTotal => MontoCuota * TotalMiembros;          // Propiedad calculada
    public List<MiembroEstadoDto> Miembros { get; set; } = new();    // Composición
}

// Program.cs — inyección de dependencias por interfaz
builder.Services.AddScoped<IPasanakuRepository, PasanakuRepository>();
builder.Services.AddSingleton<IpRateLimitService>();
```

**Qué hace:** separa responsabilidades (Controller → Interfaz → Repository → DTOs). Aplica encapsulamiento, abstracción mediante interfaz, composición, herencia (`PasanakuController : ControllerBase`) y polimorfismo: en las pruebas, un `RepositorioFalso` reemplaza a SQL Server sin tocar el controlador.  
**Por qué es importante:** permite cambiar o probar la capa de datos de forma aislada. Las pruebas unitarias existen gracias a esta interfaz.

### Fragmento 4 — Formularios y eventos → **No aplica Windows Forms (es una página web)**

El producto es una página web, por lo que no usa Windows Forms. El conocimiento equivalente (formularios con manejo de eventos) se cumple con formularios HTML y eventos JavaScript.

**Ubicación:** [`src/PasanakuFrontend/index.html`](src/PasanakuFrontend/index.html) línea 45 y [`src/PasanakuFrontend/app.js`](src/PasanakuFrontend/app.js) desde la línea 81

```html
<form id="formLogin" onsubmit="iniciarSesion(event)">
    <input type="email" id="loginCorreo" required>
    <input type="password" id="loginPassword" required>
    <button type="submit" id="btnSubmitLogin">Ingresar al Pasanaku</button>
</form>
```

```javascript
async function iniciarSesion(event) {
    event.preventDefault();                       // Control del evento submit
    const correo = document.getElementById("loginCorreo").value;
    // ...
    if (response.status === 429) {                // IP bloqueada → temporizador
        iniciarTemporizadorBloqueo(data.mensaje, data.segundosRestantes || 300);
        return;
    }
}
```

La página tiene 7 formularios con evento `submit`: `formLogin`, `formNuevoUsuario`, `formNuevoGrupo`, `formRegistrarPago`, `formPerfil`, `formPassword` y `formEditarGrupo`. También usa eventos `DOMContentLoaded`, `onchange` (vista previa del comprobante, cambio de grupo) y `onclick` (sortear turnos, entregar pozo, anular pago, cancelar Pasanaku).

### Fragmento 5 — Integración de C# con SQL Server

**Ubicación:** [`Repositories/PasanakuRepository.cs`](src/PasanakuAPI/PasanakuASPNET/Repositories/PasanakuRepository.cs) — método `CrearGrupoConMiembrosAsync`, líneas 385–456

```csharp
using var conn = await AbrirConexionAsync();
using var tx = (SqlTransaction)await conn.BeginTransactionAsync();
try
{
    // 1) Validar que todos los participantes existen y están activos (IN parametrizado)
    // 2) INSERT del grupo con OUTPUT INSERTED.ID (el organizador es el usuario del token)
    // 3) INSERT de cada miembro con su turno, en el orden sorteado
    for (int i = 0; i < ids.Count; i++)
    {
        using var cmdMiembro = new SqlCommand(sqlMiembro, conn, tx);
        cmdMiembro.Parameters.Add("@IdGrupo", SqlDbType.Int).Value = nuevoIdGrupo;
        cmdMiembro.Parameters.Add("@IdUsuario", SqlDbType.Int).Value = ids[i];
        cmdMiembro.Parameters.Add("@TurnoCobro", SqlDbType.Int).Value = i + 1;
        await cmdMiembro.ExecuteNonQueryAsync();
    }
    await tx.CommitAsync();
}
catch (SqlException)
{
    await tx.RollbackAsync();
}
```

**Qué hace:** usa ADO.NET (`Microsoft.Data.SqlClient`) con **parámetros tipados** (`SqlDbType`), que previenen la inyección SQL, y una **transacción ACID**: crea el grupo y todos sus turnos, o no crea nada.  
**Por qué es importante:** nunca queda un grupo sin miembros o con turnos incompletos. Las violaciones de `UNIQUE` (errores `2627/2601`) se traducen a mensajes claros y a HTTP 409 (correo duplicado, pago duplicado).

### Resumen Misión 01

| # | Conocimiento | Estado | Evidencia principal |
| :-: | :--- | :-: | :--- |
| 1 | Lógica (variables, condicionales, ciclos) | ✅ | `AvanzarSiguienteTurnoAsync`, `mezclarFisherYates` |
| 2 | Arreglos / colecciones | ✅ | `string[]`, `List<T>`, LINQ, `ConcurrentDictionary` |
| 3 | POO | ✅ | Interfaz + Repository, DTOs, DI, herencia, dobles de prueba |
| 4 | Formularios y eventos | ✅ (N/A Windows Forms) | Página web: 7 formularios HTML + eventos JS |
| 5 | C# + SQL Server | ✅ | ADO.NET parametrizado + transacciones + bloqueos |

---

## MISIÓN 02 — Database Assessment

**Motor:** Microsoft SQL Server 2025 Express (17.0.1000.7, instancia `.\SQLEXPRESS`, `COMPATIBILITY_LEVEL = 170`)  
**Base de datos:** `PasanakuDB` — scripts en [`database/`](database/)  
**Acceso:** ADO.NET puro desde `PasanakuRepository` (sin Entity Framework)

### Tablas existentes (esquema v2)

| Tabla | Clave | Restricciones relevantes |
| :--- | :--- | :--- |
| `Usuarios` | PK `ID` | `UNIQUE(Correo)`, `Activo` (baja lógica), `FechaRegistro`, `FechaBaja`, hash BCrypt |
| `Grupos` | PK `ID` | `CHECK` de cuota, frecuencia, estado (`Activo/Finalizado/Cancelado`) y ciclo; FK `ID_Organizador` |
| `Miembros_Grupo` | PK `(ID_Grupo, ID_Usuario)` | `UNIQUE(ID_Grupo, TurnoCobro)`; FK **sin** borrado en cascada |
| `Pagos` | PK `ID` | Índice único filtrado `(ID_Grupo, ID_Usuario, Ciclo) WHERE Anulado = 0`; columnas de anulación y de auditoría |

### Matriz CRUD

| Tabla | Create | Read | Update | Delete |
| :--- | :-: | :-: | :-: | :-: |
| `Usuarios` | **Sí**: `POST /api/Auth/registrar` | **Sí**: login, `GET /api/Pasanaku/usuarios`, `GET /api/Usuarios/me` | **Sí**: `PUT /api/Usuarios/me` (perfil) y `PUT /api/Usuarios/me/password` | **Sí (lógico)**: `DELETE /api/Usuarios/me` → `Activo = 0` (bloqueado si está en un Pasanaku activo) |
| `Grupos` | **Sí**: `POST /api/Pasanaku/grupos` (transaccional) | **Sí**: `GET /grupos` (solo los del usuario), `GET /grupo/{id}` | **Sí**: `PUT /grupo/{id}` (nombre siempre; cuota/frecuencia/fecha antes del primer pago) + ciclo/estado vía `avanzar-turno` | **Sí (lógico)**: `DELETE /grupo/{id}` → `Estado = 'Cancelado'` |
| `Miembros_Grupo` | **Sí**: dentro de la creación del grupo | **Sí**: JOIN del dashboard | **Sí**: `EstadoCobro → 'Cobrado'` al entregar el pozo | **N/A** (quitar un miembro con el Pasanaku en curso rompería los turnos) |
| `Pagos` | **Sí**: `POST /api/Pasanaku/pagar` (+ comprobante) | **Sí**: ciclo actual en el dashboard + `GET /grupo/{id}/pagos` (historial completo) | **Sí (anulación)**: `POST /grupo/{id}/pagos/{idPago}/anular`, con motivo y solo en el turno en curso | **N/A** (registro financiero; se anula, no se borra) |

### Operaciones verificadas (30/11/2026)

Las operaciones se probaron contra SQL Server 2025 Express de dos formas: con una BD nueva (`01_schema` + `02_seed`) y con una **copia de la BD real** migrada con `03_migracion_v2.sql`. La migración se ejecutó dos veces para comprobar que es idempotente.

| # | Escenario | Resultado |
| :-: | :--- | :-: |
| 1 | Login con contraseña incorrecta | 401 ✅ |
| 2 | Login con contraseña v1 en texto plano → se convierte a BCrypt | ✅ |
| 3 | Un participante solo ve sus grupos; un ajeno recibe 403 en el dashboard | ✅ |
| 4 | Un participante intenta pagar por otro | 403 ✅ |
| 5 | Pago propio / pago duplicado en el mismo turno | 200 / 409 ✅ |
| 6 | Un no organizador intenta cerrar el turno o anular | 403 ✅ |
| 7 | Cerrar turno con pagos faltantes | 400 ✅ |
| 8 | Anular un pago (organizador) → el participante puede volver a pagar | 200 → 200 ✅ |
| 9 | Anular un pago de un turno ya cerrado | 400 ✅ |
| 10 | Editar la cuota con pagos registrados / editar solo el nombre | 400 / 200 ✅ |
| 11 | **Dos cierres de turno simultáneos** | Uno 200 y otro 400; el ciclo avanzó **una sola vez** ✅ |
| 12 | Registro con correo inválido o contraseña corta | 400 con mensaje claro ✅ |
| 13 | Editar perfil / cambiar contraseña (la anterior deja de funcionar) | ✅ |
| 14 | Baja de cuenta con un Pasanaku activo / sin grupos activos → login rechazado | 400 / 200 ✅ |
| 15 | Crear grupo con un turno duplicado | 400 ✅ |
| 16 | Cancelar Pasanaku (organizador) → ya no acepta pagos | 200 → 400 ✅ |
| 17 | 5 intentos fallidos desde la misma IP | 429 ✅ |
| 18 | Al iniciar la API se convierte toda contraseña restante en texto plano | 3 convertidas, 0 en claro ✅ |

> Contexto de "guardar y continuar": en este producto equivale a que el estado del Pasanaku (turno en curso, pagos, receptor) persista en `Grupos.CicloActual` y `Pagos`. Al reiniciar la API y el navegador, el grupo demo continúa en el turno correcto con sus pagos.

### Mejoras de base de datos (todas aplicadas)

| Prioridad | Mejora | Estado |
| :-: | :--- | :-: |
| 🔴 Alta | Hashear contraseñas con BCrypt (+ conversión automática de las contraseñas v1) | ✅ |
| 🔴 Alta | Sacar la clave JWT del repositorio (*user secrets* / variables de entorno); la cadena de producción también va por variable de entorno | ✅ |
| 🔴 Alta | Login SQL `pasanaku_api` de mínimo privilegio ([`04_usuario_api.sql`](database/04_usuario_api.sql)) | ✅ |
| 🟠 Media | Bloqueo de concurrencia en el cierre de turno y en los pagos (`UPDLOCK/HOLDLOCK` + `WHERE CicloActual = @Ciclo`) | ✅ |
| 🟠 Media | Permisos por grupo: organizador / participante / ajeno | ✅ |
| 🟠 Media | Scripts separados, sin rutas fijas de `.mdf/.ldf`, con BOM UTF-8 para que los acentos no se dañen | ✅ |
| 🟠 Media | `AUTO_CLOSE OFF` | ✅ |
| 🟢 Baja | Índices `IX_Pagos_Grupo_Ciclo` e `IX_Miembros_Grupo_Usuario`; columnas de auditoría | ✅ |
| 🟢 Baja | Estado `'Pendiente'` (sin uso) reemplazado por `'Cancelado'` | ✅ |
| 🟢 Baja | Plan de respaldos ([`05_backup.sql`](database/05_backup.sql) + Programador de tareas) | ✅ |

---

## MISIÓN 03 — Infrastructure Request (Proxmox)

**Solicitud preliminar de infraestructura — Pasanaku Digital**  
*Sujeta a revisión y autorización del docente.*

### 1. ¿Qué componentes necesitan instalarse en un servidor?

| Componente | Descripción |
| :--- | :--- |
| **Web API** `PasanakuAPI` | ASP.NET Core (.NET 10) publicada en *Release* (perfil `FolderProfile.pubxml`) |
| **Frontend estático** | `index.html`, `app.js`, `style.css`, `config.js`. Se puede copiar al `wwwroot` de la API (ya sirve `index.html` por defecto) o publicar como sitio aparte |
| **Base de datos** `PasanakuDB` | SQL Server + scripts `01_schema.sql`, `02_seed.sql` (opcional), `04_usuario_api.sql` |
| **Almacenamiento de comprobantes** | Carpeta `wwwroot/comprobantes` (imágenes/PDF de hasta 5 MB cada uno) |
| **Respaldos** | Tarea programada con `05_backup.sql` + copia de `wwwroot/comprobantes` |
| **Certificado TLS** | Para servir por HTTPS (JWT y `UseHttpsRedirection`) |

### 2. ¿Qué sistema operativo y software se necesitan?

**Opción recomendada (igual al entorno de desarrollo):**

| Software | Versión |
| :--- | :--- |
| Sistema operativo | **Windows Server 2022 Standard** (o 2025) |
| Servidor web | IIS 10 + **ASP.NET Core 10.0 Hosting Bundle** |
| Base de datos | **SQL Server 2025 Express** (autenticación mixta para el login `pasanaku_api`) |
| Administración | SQL Server Management Studio (SSMS), RDP |

**Alternativa propuesta por el equipo: Linux (Ubuntu Server + Nginx)**

| Software | Versión |
| :--- | :--- |
| Sistema operativo | **Ubuntu Server 24.04 LTS x64** |
| API | **ASP.NET Core Runtime 10** (Kestrel como servicio `systemd`). No hace falta el SDK si se publica la aplicación ya compilada |
| Frontend y proxy | **Nginx**: sirve los archivos estáticos, termina HTTPS y reenvía `/api` a Kestrel |
| Base de datos | **SQL Server 2025 (17.x) Express para Linux**, con CU 1 o posterior para Ubuntu 24.04 |

Referencias: [.NET 10 en Ubuntu](https://learn.microsoft.com/en-us/dotnet/core/install/linux-ubuntu-decision) · [SQL Server 2025 en Linux](https://learn.microsoft.com/en-us/sql/linux/sql-server-linux-whats-new-2025?view=sql-server-ver17)

La API ya usa autenticación SQL (`pasanaku_api`) y `ForwardedHeaders`, que toma la IP real del cliente cuando Nginx está en el mismo servidor. Por eso cualquiera de las dos opciones funciona sin cambios de código. Ubuntu consume menos recursos base; Windows Server es igual al entorno donde se desarrolló y probó el sistema. La elección final queda a criterio del docente según la plantilla disponible en Proxmox.

**Variables de entorno de la API en el servidor:**

```text
ASPNETCORE_ENVIRONMENT=Production
Jwt__Key=<clave aleatoria de 32+ caracteres>
ConnectionStrings__SqlServerConnection=Server=localhost\SQLEXPRESS;Database=PasanakuDB;User Id=pasanaku_api;Password=<...>;Encrypt=True;TrustServerCertificate=True;
Cors__OrigenesPermitidos__0=https://<dominio-del-frontend>   (solo si el frontend está en otro origen)
```

### 3. ¿Cuántos recursos se requieren?

**Una (1) máquina virtual** con API + BD:

| Recurso | Solicitado |
| :--- | :--- |
| vCPU | **2 vCPU** |
| RAM | **6 GB** |
| Almacenamiento | **80 GB** (disco SSD/virtio) |
| Red | 1 interfaz, IP fija en la red del laboratorio |

**Escenario ampliado (si la capacidad de Proxmox lo permite):** **4 vCPU, 8 GB de RAM y 80 GB SSD**. Este escenario da margen para varias sesiones de aula simultáneas con el sistema operativo, el proxy web, la API y la base de datos en la misma VM. Con esa capacidad, la API y la base de datos también podrían separarse en dos máquinas virtuales.

### 4. ¿Qué motor de base de datos y versión se utilizan?

**Microsoft SQL Server 2025 Express Edition** (versión 17.0.1000.7, nivel de compatibilidad `170`), con acceso mediante `Microsoft.Data.SqlClient 7.1.2`.

### 5. ¿Cómo se conectarán los usuarios o las aplicaciones al servidor?

```text
 Navegador del usuario ──HTTPS :443──▶ IIS / Kestrel ──▶ PasanakuAPI (/api/...)
                                             │                 │
                                     archivos estáticos   ADO.NET (localhost)
                                     (index.html, JS,     login pasanaku_api
                                      comprobantes)            │
                                                               ▼
                                                        SQL Server Express
```

- Los usuarios entran desde el **navegador** a `https://<ip-o-dominio-del-servidor>/`.
- El frontend llama a la API con `fetch` y un token **JWT**. Al desplegar solo se edita `config.js` (`PASANAKU_API_ORIGIN`).
- SQL Server escucha **solo en local**; la API usa el login `pasanaku_api` (solo lectura/escritura de datos).
- Puertos abiertos: **443** (HTTPS) y **80** (redirige a HTTPS). Administración por **RDP 3389** solo desde la red del docente/equipo.
- CORS: en producción solo se permiten los orígenes de `Cors:OrigenesPermitidos`. Si el frontend se sirve desde la propia API, no hace falta configurarlo.

### 6. ¿Qué justifica los recursos solicitados?

- **2 vCPU:** un núcleo para IIS/ASP.NET Core y otro para SQL Server. Con 1 vCPU, Windows Server se satura durante las actualizaciones o con la BD activa. La carga esperada es baja (decenas de usuarios concurrentes en la demo); el hash BCrypt (~100 ms por inicio de sesión) también usa CPU.
- **6 GB de RAM:** Windows Server ≈ 2 GB; SQL Server Express, con memoria de *buffer pool* limitada por la edición, ≈ 1.5–2 GB; la API .NET ≈ 300–500 MB; el resto es margen para IIS, SSMS y actualizaciones.
- **80 GB de disco:** Windows Server y sus actualizaciones ≈ 35–40 GB; SQL Server y SSMS ≈ 6 GB; la BD es pequeña (muy por debajo del límite de Express); los comprobantes ocupan hasta 5 MB cada uno (≈ 1 000 comprobantes ≈ 5 GB); el resto cubre 14 días de respaldos locales.
- **Una sola VM:** el volumen de datos y usuarios no justifica separar la BD de la aplicación. Si el docente lo autoriza, la BD podría pasar a una segunda VM en una etapa posterior.

---

## 4. Mejoras implementadas tras la revisión

| Área | Cambio | Archivos |
| :--- | :--- | :--- |
| Seguridad | Contraseñas con BCrypt (registro, login, cambio de contraseña) y conversión automática de las v1 al iniciar la API y en cada login | `Services/PasswordService.cs`, `PasanakuRepository.cs`, `Program.cs` |
| Seguridad | Clave JWT fuera del repositorio (*user secrets* en local, `Jwt__Key` en el servidor); la API no arranca sin una clave de 32+ caracteres | `Program.cs`, `appsettings*.json`, `PasanakuAPI.csproj` |
| Seguridad | Roles organizador/participante: solo el organizador cierra turnos, edita, cancela y anula; cada participante paga solo lo suyo; nadie ve grupos ajenos | `PasanakuRepository.cs`, `PasanakuController.cs` |
| Seguridad | El ID del usuario se toma siempre del token, nunca del cuerpo de la petición | `ControllerExtensions.cs` |
| Seguridad | `X-Forwarded-For` ya no se lee a mano (un cliente podía falsificarlo para evadir el bloqueo); se usa `ForwardedHeaders`, que solo confía en proxies locales | `AuthController.cs`, `Program.cs` |
| Seguridad | CORS configurable por entorno; el frontend escapa el HTML de los datos de usuario (prevención de XSS) | `Program.cs`, `app.js` |
| Seguridad | Validación de entrada con DataAnnotations y mensajes en español (`{ mensaje }`) | `Models/PasanakuModels.cs`, `Program.cs` |
| Datos | Esquema v2, migración idempotente, usuario SQL de mínimo privilegio, respaldos | `database/01…05_*.sql` |
| Concurrencia | Bloqueo de la fila del grupo en pagos, anulaciones y cierre de turno | `PasanakuRepository.cs` |
| CRUD | Perfil, contraseña, baja de cuenta, edición/cancelación del Pasanaku, historial y anulación de pagos (API + página) | `UsuariosController.cs`, `PasanakuController.cs`, `index.html`, `app.js`, `style.css` |
| Calidad | Interfaz `IPasanakuRepository`, resultados tipados (`ResultadoOperacion` → 400/403/404/409) y 24 pruebas unitarias | `IPasanakuRepository.cs`, `ResultadoOperacion.cs`, `PasanakuAPI.Tests/` |
| Despliegue | Origen de la API configurable en `config.js`; la API puede servir el frontend desde `wwwroot` | `config.js`, `Program.cs` |

**Para actualizar una instalación existente:**

```powershell
sqlcmd -S .\SQLEXPRESS -E -C -i database\03_migracion_v2.sql
cd src\PasanakuAPI\PasanakuASPNET
dotnet user-secrets set "Jwt:Key" "<clave-aleatoria-de-32+-caracteres>"
```

**Pendientes fuera del alcance de esta jornada:** agregar un `.gitignore` (las carpetas `bin/`, `obj/` y `.vs/` siguen versionadas) y rotar la clave JWT anterior. Esa clave quedó en el historial de Git; ya no se usa, pero conviene asumir que está comprometida.

---

## Evidencias

- Código fuente: [`src/PasanakuAPI/PasanakuASPNET`](src/PasanakuAPI/PasanakuASPNET), [`src/PasanakuFrontend`](src/PasanakuFrontend)
- Pruebas unitarias: [`src/PasanakuAPI/PasanakuAPI.Tests`](src/PasanakuAPI/PasanakuAPI.Tests). Resultado: `Superado: 24, Con error: 0`
- Scripts de base de datos: [`database/`](database/)
- Arquitectura y modelo de datos: [`docs/arquitectura.md`](docs/arquitectura.md), [`docs/modelo-de-datos.md`](docs/modelo-de-datos.md), [`docs/diagramas/diagramas-arquitectura-y-bd.md`](docs/diagramas/diagramas-arquitectura-y-bd.md)
