# INFORME — PROYECTO SEMESTRAL PASANAKU DIGITAL

**Misiones 01, 02 y 03**  
**Propósito:** evaluación técnica, revisión de base de datos y solicitud preliminar de infraestructura para revisión del docente.

> La revisión de código y scripts fue estática. No se ejecutaron pruebas conectadas a una instancia de SQL Server.

---

## MISIÓN 01 — Technical Assessment

### Contexto

Pasanaku Digital es una aplicación web con frontend HTML, CSS y JavaScript, API ASP.NET Core en C# y base de datos SQL Server. Windows Forms no forma parte de esta arquitectura: la interacción se realiza desde el navegador.

### 1. Lógica de programación: condición

**Ubicación:** `src/PasanakuAPI/PasanakuASPNET/Repositories/PasanakuRepository.cs`, método `CrearGrupoConMiembrosAsync`, líneas 124–169.

```csharp
if (req.IdsUsuariosOrdenados == null || req.IdsUsuariosOrdenados.Count < 2)
    return (false, "Un Pasanaku necesita al menos 2 participantes asignados.", 0);
```

**Qué hace e importancia:** comprueba que haya al menos dos participantes antes de crear un grupo. Evita iniciar un Pasanaku incompleto.

### 2. Arreglos o colecciones

**Ubicación:** `PasanakuRepository.cs`, método `ObtenerTodosLosUsuariosAsync`, líneas 75–96.

```csharp
public async Task<List<UsuarioSimpleDto>> ObtenerTodosLosUsuariosAsync()
{
    var lista = new List<UsuarioSimpleDto>();
    using var conn = new SqlConnection(_connectionString);
    await conn.OpenAsync();

    string sql = "SELECT ID, Nombre + ' ' + Apellido, Telefono, Correo FROM Usuarios ORDER BY Nombre ASC;";
    using var cmd = new SqlCommand(sql, conn);
    using var reader = await cmd.ExecuteReaderAsync();

    while (await reader.ReadAsync())
    {
        lista.Add(new UsuarioSimpleDto
        {
            IdUsuario = reader.GetInt32(0),
            NombreCompleto = reader.GetString(1),
            Telefono = reader.GetString(2),
            Correo = reader.GetString(3)
        });
    }

    return lista;
}
```

**Qué hace e importancia:** forma una lista de usuarios recuperados de la base de datos para que la API pueda devolverlos y el organizador los asigne a grupos.

### 3. Programación orientada a objetos

**Ubicación:** `PasanakuRepository.cs`, clase `PasanakuRepository`, líneas 6–14; inyección en `Controllers/PasanakuController.cs`, líneas 11–17.

```csharp
public class PasanakuRepository
{
    private readonly string _connectionString;

    public PasanakuRepository(IConfiguration configuration)
    {
        _connectionString = configuration.GetConnectionString("SqlServerConnection")
            ?? throw new InvalidOperationException("Cadena de conexión no configurada.");
    }
}
```

**Qué hace e importancia:** encapsula el acceso a datos en una clase repositorio. El controlador recibe el repositorio mediante inyección de dependencias, separando la API de las consultas SQL y facilitando el mantenimiento.

### 4. Formularios y eventos en Windows Forms

**Estado:** no aplica a la arquitectura implementada. Pasanaku es una aplicación web que utiliza formularios web y eventos del navegador, no ventanas de Windows Forms. La interacción se realiza desde el frontend JavaScript mediante solicitudes HTTP a la API.

### 5. Integración de C# con SQL Server

**Ubicación:** `PasanakuRepository.cs`, método `RegistrarPagoCicloActualAsync`, líneas 255–299.

```csharp
string sqlInsert = @"
    INSERT INTO Pagos (ID_Grupo, ID_Usuario, Monto, FechaPago, CicloCorrespondiente)
    VALUES (@IdGrupo, @IdUsuario, @Monto, GETDATE(), @Ciclo);";

using var cmdInsert = new SqlCommand(sqlInsert, conn);
cmdInsert.Parameters.AddWithValue("@IdGrupo", idGrupo);
cmdInsert.Parameters.AddWithValue("@IdUsuario", idUsuario);
cmdInsert.Parameters.AddWithValue("@Monto", montoCuota);
cmdInsert.Parameters.AddWithValue("@Ciclo", cicloActual);
await cmdInsert.ExecuteNonQueryAsync();
```

**Qué hace e importancia:** registra un pago en SQL Server usando parámetros para los valores. Es una operación central del producto porque actualiza el estado de aportes del ciclo.

### Conclusión de la Misión 01

El proyecto demuestra lógica de programación, uso de colecciones, orientación a objetos e integración de C# con SQL Server. Windows Forms no corresponde porque la interfaz es web. La revisión confirma que el código existe, pero no sustituye una prueba conectada a la base de datos.

---

## MISIÓN 02 — Database Assessment

### Tablas identificadas

El proyecto utiliza las tablas `Usuarios`, `Grupos`, `Miembros_Grupo` y `Pagos`.

| Tabla | Create | Read | Update | Delete |
|---|---|---|---|---|
| Usuarios | Sí — registro desde la API | Sí — login y listado | Pendiente — no se encontró ruta de edición | Pendiente — no se encontró ruta de eliminación |
| Grupos | Sí — creación transaccional con miembros | Sí — listado y dashboard | Sí — avance de ciclo y estado al cerrar turno | Pendiente — no se encontró ruta de eliminación |
| Miembros_Grupo | Sí — se crean junto al grupo | Sí — dashboard | Sí — se marca el cobro al cerrar turno | Pendiente — no se encontró ruta de eliminación |
| Pagos | Sí — registro por ciclo | Sí — estado y pagos del ciclo en el dashboard | N/A — se conserva como historial | N/A — conviene conservar el historial; definir una reversión auditable si se necesita corregir |

### Estado de la integración

`PasanakuRepository` utiliza `Microsoft.Data.SqlClient` y contiene consultas y escrituras para usuarios, grupos, miembros y pagos. La creación del grupo y sus miembros usa una transacción. El cierre de turno verifica que todos hayan pagado y luego actualiza el turno o finaliza el grupo dentro de una transacción. `PasanakuController` expone rutas GET y POST; la clase lleva `[Authorize]`.

La revisión confirma estas rutas en el código, pero no ejecutó llamadas ni validó la instancia SQL configurada. El login del repositorio compara la contraseña recibida con el campo `PasswordHash`; debe verificarse que el almacenamiento y la validación utilicen hashes de contraseñas de forma segura antes de un despliegue.

### Mejoras pendientes de base de datos

1. Probar conexión, registro, consulta, pagos y cierre de turno contra una base de prueba.
2. Revisar el almacenamiento y la comprobación de contraseñas para evitar guardarlas en texto plano.
3. Definir la edición o desactivación de usuarios, grupos y miembros.
4. Para corregir pagos, preferir una reversión auditable en vez de borrar registros directamente.
5. Comprobar que el usuario pertenezca al grupo antes de aceptar un pago y revisar el comportamiento ante operaciones simultáneas.
6. Alinear el README, los scripts y la configuración con la estructura realmente entregada.

---

## MISIÓN 03 — Infrastructure Request

**Solicitud preliminar sujeta a revisión y autorización docente.** La propuesta considera una máquina virtual combinada para un MVP de aula. Si la capacidad de Proxmox lo permite, la API y la base de datos podrían instalarse en máquinas virtuales separadas.

### Recursos solicitados

| Recurso | Solicitud preliminar |
|---|---|
| vCPU | 4 |
| RAM | 8 GB |
| Almacenamiento | 80 GB SSD virtual |
| Sistema operativo | Ubuntu Server 24.04 LTS x64 |
| API | ASP.NET Core Runtime 10 |
| Frontend y proxy | Nginx para archivos estáticos, HTTPS y proxy inverso |
| Motor de base de datos | SQL Server 2025 (17.x) Express, con CU 1 o posterior para Ubuntu 24.04 |
| Base de datos | `PasanakuDB` |

### Respuestas a la solicitud

1. **Componentes que se instalarían en el servidor:** API ASP.NET Core, frontend web estático, Nginx, SQL Server y la base `PasanakuDB`. El backend usa ADO.NET para acceder a SQL Server.
2. **Sistema operativo y software:** Ubuntu Server 24.04 LTS x64, .NET 10 ASP.NET Core Runtime, Nginx y SQL Server 2025 Express. [.NET 10 y Ubuntu](https://learn.microsoft.com/en-us/dotnet/core/install/linux-ubuntu-decision), [SQL Server 2025 en Linux](https://learn.microsoft.com/en-us/sql/linux/sql-server-linux-whats-new-2025?view=sql-server-ver17). No sería necesario instalar el SDK de desarrollo si se publica la aplicación ya compilada.
3. **Recursos:** 4 vCPU, 8 GB de RAM y 80 GB de almacenamiento.
4. **Motor y versión:** los archivos indican SQL Server y `PasanakuDB`, pero no especifican una versión. Se propone SQL Server 2025 Express para el entorno de laboratorio. La compatibilidad del script debe verificarse durante la instalación.
5. **Conexión de usuarios y aplicaciones:** los participantes ingresarían desde un navegador a una dirección HTTPS del aula. Nginx serviría el frontend y reenviaría las solicitudes de API a ASP.NET Core. La API se conectaría a SQL Server mediante la interfaz local o una red privada. El puerto SQL 1433 no debería estar disponible para los usuarios. También se debe cambiar la URL del frontend que actualmente apunta a `https://localhost:7056/api` por la dirección del servidor.
6. **Justificación de los recursos:** la máquina virtual ejecutaría el sistema operativo, el proxy web, la API y la base de datos. 4 vCPU y 8 GB de RAM ofrecen capacidad inicial para varias sesiones de aula con baja concurrencia. 80 GB permiten alojar el sistema, paquetes, base de datos, logs y respaldos iniciales.

### Configuración para el piloto

- Guardar la cadena de conexión y la clave JWT fuera de los archivos versionados, usando secretos o variables de entorno aprobadas por el docente.
- Configurar HTTPS con un certificado del entorno de laboratorio.
- Permitir HTTPS (443) a los usuarios; limitar SSH a administración y SQL 1433 a la conexión local o privada.
- Programar respaldos diarios y comprobar una restauración. Los snapshots de Proxmox no reemplazan los respaldos de SQL Server.

### Solicitud para aprobación

Asignar estos recursos como entorno de laboratorio, sujeto a disponibilidad del clúster Proxmox y autorización del docente. Después del piloto, se pueden ajustar según el consumo real.
