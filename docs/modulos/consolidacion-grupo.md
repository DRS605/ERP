# Consolidación de grupo

Cuadro de mando que **suma varias sociedades (empresas) de un mismo grupo** en una vista única,
con desglose por sociedad. Pensado para holdings y grupos con varias sociedades (segmento
*enterprise* / mediana empresa).

## Qué consolida

Por cada sociedad del grupo y para el ejercicio elegido:

- **Ventas**: base imponible de las facturas emitidas (excluye anuladas/rectificadas).
- **Gastos**: base imponible de los gastos registrados.
- **Resultado**: ventas − gastos.
- **Tesorería**: saldo de las cuentas bancarias (posición de bancos).

Y a nivel grupo, la suma de todas las sociedades visibles, más el porcentaje de ventas que
aporta cada una.

## Acceso y seguridad

- Solo se consolidan las sociedades del grupo **en las que el usuario tiene membresía activa**.
  Si el usuario no ve todas, el cuadro indica «Consolidando X de Y sociedades».
- Requiere el permiso de informes (`InformeLeer`).
- El aislamiento multiempresa se mantiene: la consulta recorre las sociedades **fijando el
  contexto de empresa en cada una** (`IContextoEmpresaMutable`), de modo que el filtro
  multiempresa de EF Core y la Row-Level Security de PostgreSQL quedan alineados con la sociedad
  consultada. No se usan consultas cross-empresa que esquiven la RLS.

## API

```
GET /grupo/consolidado?ejercicio=2026
```

Respuesta (`ConsolidadoGrupoDto`):

```json
{
  "ejercicio": 2026,
  "sociedadesGrupo": 2,
  "sociedadesVisibles": 2,
  "ventas": 800.00,
  "gastos": 300.00,
  "resultado": 500.00,
  "tesoreria": 0.00,
  "sociedades": [
    { "empresaId": "…", "sociedad": "Filial Dos SL", "ventas": 500.00, "gastos": 200.00, "resultado": 300.00, "tesoreria": 0.00 },
    { "empresaId": "…", "sociedad": "Empresa de Pruebas SL", "ventas": 300.00, "gastos": 100.00, "resultado": 200.00, "tesoreria": 0.00 }
  ]
}
```

## Interfaz

En **Análisis de gestión** aparece una pestaña **«Grupo»** cuando el grupo tiene más de una
sociedad: KPIs del grupo (ventas, gastos, resultado, tesorería) y una tabla por sociedad con su
aportación (% de ventas) y el total del grupo.

## Arquitectura

- Dominio/Aplicación: `AlxorCore.Analitica.Aplicacion.Consolidacion` (DTOs + `ConsolidadorGrupo`,
  lógica pura de suma y orden, testeable de forma aislada).
- API: `EndpointsConsolidacion` (`/grupo/consolidado`), que orquesta la iteración por sociedad y
  reutiliza las consultas por empresa ya existentes de Facturación, Gastos y Tesorería.
- Nuevo puerto `IConsultasOrganizacion.ListarEmpresasDeGrupoAsync(grupoId)` para enumerar las
  sociedades del grupo.
- Sin cambios de esquema (solo lectura): no requiere migración.
