# Modelo de Datos (SQL Server en 3FN)

## 1. Justificación de Normalización (Tercera Forma Normal - 3FN)
* **1FN:** Todos los atributos son atómicos y cada tabla posee una clave primaria definida.
* **2FN:** En la tabla intermedia `Miembros_Grupo` (cuya clave primaria compuesta es `(ID_Grupo, ID_Usuario)`), los atributos `TurnoCobro` y `EstadoCobro` dependen funcionalmente de la combinación completa del grupo y del usuario, no de uno solo.
* **3FN:** No existen dependencias transitivas. Por ejemplo, el `PozoTotal` o el `MontoRecaudadoCiclo` no se almacenan como columnas redundantes en la tabla `Grupos`, sino que se calculan a partir de `MontoCuota` y los registros reales de `Pagos`.

---

## 2. Diccionario de Tablas

### 2.1. Tabla `Usuarios`
Almacena la identidad y credenciales de acceso de cada participante.
* `ID` (`INT IDENTITY PRIMARY KEY`): Identificador único.
* `Nombre`, `Apellido` (`NVARCHAR(50) NOT NULL`): Datos personales.
* `Telefono` (`VARCHAR(20) NOT NULL`): Número de contacto.
* `Correo` (`VARCHAR(100) NOT NULL UNIQUE`): Correo único para inicio de sesión.
* `PasswordHash` (`VARCHAR(256) NOT NULL`): Hash **BCrypt** (factor 11, sal por usuario). Nunca se guarda la contraseña en texto plano.
* `Activo` (`BIT NOT NULL DEFAULT 1`): Baja lógica de la cuenta.
* `FechaRegistro` (`DATETIME2 DEFAULT SYSDATETIME()`), `FechaBaja` (`DATETIME2 NULL`): Auditoría.

### 2.2. Tabla `Grupos`
Define los parámetros financieros y el ciclo vigente de cada Pasanaku.
* `ID` (`INT IDENTITY PRIMARY KEY`): Identificador del grupo.
* `Nombre` (`NVARCHAR(100) NOT NULL`): Nombre descriptivo del Pasanaku.
* `MontoCuota` (`DECIMAL(10,2) NOT NULL CHECK > 0`): Valor en Bs. de cada aporte individual.
* `Frecuencia` (`VARCHAR(20) CHECK IN ('Semanal', 'Quincenal', 'Mensual')`).
* `FechaInicio` (`DATE NOT NULL`).
* `CicloActual` (`INT NOT NULL DEFAULT 1`): Indica el número de turno que se está jugando actualmente.
* `Estado` (`VARCHAR(20) CHECK IN ('Activo', 'Finalizado', 'Cancelado')`): `Cancelado` es la baja lógica del grupo.
* `ID_Organizador` (`INT FK → Usuarios`): Usuario que creó el grupo; es el único que puede editarlo, cancelarlo, anular pagos y cerrar turnos.
* `FechaCreacion` (`DATETIME2 DEFAULT SYSDATETIME()`): Auditoría.

### 2.3. Tabla `Miembros_Grupo`
Resuelve la relación muchos a muchos ($N:M$) entre `Grupos` y `Usuarios` y asigna el turno de cobro.
* `ID_Grupo` (`INT FK`), `ID_Usuario` (`INT FK`): Clave primaria compuesta. Las FK **no** borran en cascada: los datos financieros nunca se eliminan físicamente.
* `TurnoCobro` (`INT NOT NULL CHECK > 0`): Orden en que el miembro recibe el pozo. Posee restricción `UNIQUE (ID_Grupo, TurnoCobro)`.
* `EstadoCobro` (`VARCHAR(20) CHECK IN ('Pendiente', 'Cobrado')`).

### 2.4. Tabla `Pagos`
Registra cada aporte realizado por un miembro en un ciclo determinado.
* `ID` (`INT IDENTITY PRIMARY KEY`).
* `ID_Grupo`, `ID_Usuario` (`FK` compuesta hacia `Miembros_Grupo`).
* `Monto` (`DECIMAL(10,2) NOT NULL`).
* `FechaPago` (`DATETIME DEFAULT GETDATE()`).
* `CicloCorrespondiente` (`INT NOT NULL`): Turno al que corresponde el pago. Índice único filtrado `UX_Pagos_Vigente_Por_Ciclo (ID_Grupo, ID_Usuario, CicloCorrespondiente) WHERE Anulado = 0`: un solo pago **vigente** por participante y turno.
* `ComprobanteUrl` (`NVARCHAR(300) NULL`): Ruta del comprobante subido.
* `ID_UsuarioRegistro` (`INT FK NULL`): Quién registró el pago.
* `Anulado` (`BIT DEFAULT 0`), `FechaAnulacion`, `MotivoAnulacion`, `ID_UsuarioAnulo`: Anulación controlada (solo el organizador y solo en el turno en curso). El pago anulado se conserva para auditoría.

---

## 3. Índices

| Índice | Tabla | Propósito |
| :--- | :--- | :--- |
| `UX_Pagos_Vigente_Por_Ciclo` (único, filtrado) | `Pagos` | Impide pagos duplicados vigentes en el mismo turno |
| `IX_Pagos_Grupo_Ciclo` | `Pagos` | Dashboard y verificación de cierre de turno |
| `IX_Miembros_Grupo_Usuario` | `Miembros_Grupo` | Listar los grupos de un usuario |

---

## 4. Scripts

| Script | Uso |
| :--- | :--- |
| [`database/01_schema.sql`](../database/01_schema.sql) | Crea `PasanakuDB` y el esquema v2 (sin rutas fijas de archivos, `AUTO_CLOSE OFF`) |
| [`database/02_seed.sql`](../database/02_seed.sql) | Datos de demostración (contraseña `123456`, guardada como BCrypt) |
| [`database/03_migracion_v2.sql`](../database/03_migracion_v2.sql) | Actualiza una BD creada con el script v1 sin perder datos (idempotente) |
| [`database/04_usuario_api.sql`](../database/04_usuario_api.sql) | Login SQL `pasanaku_api` de mínimo privilegio para el servidor |
| [`database/05_backup.sql`](../database/05_backup.sql) | Respaldo completo verificado + instrucciones de programación diaria |