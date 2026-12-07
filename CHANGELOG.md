# Historial de cambios

## v1.0.0-rc.1 — 06/12/2026
Primera Release Candidate. Detalle en [docs/releases/v1.0.0-rc.1.md](docs/releases/v1.0.0-rc.1.md).
- Ejecución en red local (la API sirve el frontend) y script `iniciar.ps1`.
- Paquete autónomo para Windows y Release automática con GitHub Actions.
- Endpoint `/api/salud`; `01_schema.sql` repetible; `.gitignore`.

## Engineering Review — 30/11/2026
- BCrypt, clave JWT fuera del repositorio, roles organizador/participante.
- CRUD completo: perfil, contraseña, baja de cuenta, edición y cancelación del Pasanaku, historial y anulación de pagos.
- Esquema v2 con bajas lógicas, migración, usuario SQL y respaldos; 24 pruebas unitarias.

## MVP — noviembre 2026
- Login, registro, creación de grupos con sorteo, dashboard, pagos con comprobante y avance de turno.
