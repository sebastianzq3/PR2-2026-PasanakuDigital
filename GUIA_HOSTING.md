# Publicar Pasanaku Digital en un hosting (link público)

Pensado para MonsterASP.NET (plan gratuito: 1 sitio + 1 base MSSQL, .NET 10); sirve igual en otros hostings ASP.NET con SQL Server.

## 1. En el panel del hosting
1. Crea el **sitio web** y la **base de datos MSSQL**.
2. Copia la **cadena de conexión** de la base de datos.

## 2. Cargar la base de datos
Conéctate a esa base (SSMS con los datos del panel, o la herramienta *WebMSSQL* del panel),
abre `database/hosting_setup.sql` y ejecútalo completo. Crea las tablas y los datos de prueba
(`valeria@pasanaku.bo` / `123456`). Es repetible: si ya existe no borra nada.

## 3. Generar el paquete (en tu PC, con SDK .NET 10)
```powershell
powershell -ExecutionPolicy Bypass -File .\publicar-hosting.ps1
```
Pega la cadena de conexión cuando la pida. Genera `publish_hosting/` y `PasanakuDigital_hosting.zip`
con la clave JWT ya configurada.

## 4. Subir
Sube **el contenido** de `publish_hosting/` (o el ZIP y descomprímelo en el panel) a la carpeta
raíz del sitio, usando WebFTP/FTP del panel o "Publicar" de Visual Studio.

## 5. Probar
- `https://TU-SITIO/api/salud` debe responder `"baseDeDatos":"conectada"`.
- `https://TU-SITIO/` abre la aplicación.

Si da error 500: revisa el log de la aplicación en el panel (casi siempre es la cadena de conexión).
