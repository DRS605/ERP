import { useEffect, useMemo, useState } from "react";
import { EnSuMoneda } from "../components/CampoDivisa";
import { DataTable, useTabla, type Columna } from "../components/DataTable";
import { Enlace } from "../components/Enlace";
import { api } from "../lib/cliente";
import { conSuSigno, type DiferenciaCambio, type DiferenciasCambio as Informe } from "../lib/cobros";
import { consultaDe } from "../lib/documentosAlmacen";
import { eur, fecha } from "../lib/format";
import { anioActual, hoyIso } from "../lib/hoy";

/** Lo que se ha ganado o perdido con el cambio al cobrar y pagar facturas que no van en euros, con la cuenta contable a la que va. */
export function DiferenciasCambio() {
  const [filtros, setFiltros] = useState({ desde: `${anioActual()}-01-01`, hasta: hoyIso() });
  const [informe, setInforme] = useState<Informe | null>(null);
  const [error, setError] = useState("");
  const consulta = consultaDe(filtros);
  useEffect(() => {
    let vigente = true;
    api.get<Informe>(`/tesoreria/diferencias-cambio${consulta}`)
      .then((i) => { if (vigente) { setInforme({ ...i, movimientos: i?.movimientos ?? [] }); setError(""); } })
      .catch((e: Error) => vigente && setError(e.message));
    return () => { vigente = false; };
  }, [consulta]);

  const columnas: Columna<DiferenciaCambio>[] = useMemo(() => [
    { clave: "fecha", titulo: "Fecha", valor: (d) => d.fecha, render: (d) => fecha(d.fecha) },
    { clave: "clase", titulo: "Movimiento", filtro: "opciones", valor: (d) => (d.esPago ? "Pago" : "Cobro"), render: (d) => (d.esPago ? "Pago" : "Cobro") },
    { clave: "factura", titulo: "Factura", valor: (d) => d.factura, render: (d) => <Enlace a={`/${d.esPago ? "facturas-compra" : "facturas"}/${d.facturaId}`}>{d.factura}</Enlace> },
    { clave: "tercero", titulo: "Cliente o proveedor", render: (d) => d.tercero },
    { clave: "saldado", titulo: "Importe en la factura", numerica: true, valor: (d) => d.saldado, suma: (t) => eur(t), render: (d) => <>{eur(d.saldado)}<EnSuMoneda divisa={d.divisa} importe={d.importeDivisa} /></> },
    { clave: "banco", titulo: "Importe en el banco", numerica: true, valor: (d) => d.enBanco, suma: (t) => eur(t), render: (d) => eur(d.enBanco) },
    { clave: "diferencia", titulo: "Diferencia", numerica: true, valor: (d) => d.diferencia, suma: (t) => conSuSigno(t), render: (d) => <strong className={d.diferencia < 0 ? "mal" : undefined}>{conSuSigno(d.diferencia)}</strong> },
    { clave: "cuenta", titulo: "Cuenta", filtro: "opciones", valor: (d) => d.cuenta, render: (d) => <span className="mono">{d.cuenta}</span> },
  ], []);
  const tabla = useTabla(columnas, informe?.movimientos ?? []);
  const poner = (cambio: Partial<typeof filtros>) => setFiltros((f) => ({ ...f, ...cambio }));

  return (
    <div>
      <div className="cabecera-lista">
        <h1>Diferencias de cambio</h1>
        <div className="acciones-lista">
          <label className="entre-fechas">Desde <input type="date" value={filtros.desde} max={filtros.hasta || undefined} onChange={(e) => poner({ desde: e.target.value })} /></label>
          <label className="entre-fechas">Hasta <input type="date" value={filtros.hasta} min={filtros.desde || undefined} onChange={(e) => poner({ hasta: e.target.value })} /></label>
        </div>
      </div>
      {error && <p className="aviso error" role="alert">{error}</p>}
      {informe === null && !error && <p className="muted">Cargando…</p>}
      {informe && (
        <>
          {informe.movimientos.length > 0 && (
            <p>
              Ganado <strong>{eur(informe.ganado)}</strong> (768) y perdido <strong>{eur(informe.perdido)}</strong> (668): <strong className={informe.neto < 0 ? "mal" : undefined}>{conSuSigno(informe.neto)}</strong>.
            </p>
          )}
          <div className="tarjeta-lista">
            <DataTable tabla={tabla} nombres={["movimiento", "movimientos"]} exportarComo="diferencias-de-cambio" claveFila={(d) => d.id} vacio="Sin diferencias de cambio en el periodo." />
          </div>
        </>
      )}
    </div>
  );
}
