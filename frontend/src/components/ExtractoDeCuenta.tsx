import { useCallback, useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { RUTA_CUENTAS } from "../lib/cuentasBancarias";
import { eur, fecha } from "../lib/format";
import { hoyIso, inicioDeMes } from "../lib/hoy";
import { gestiona, nombreTipo, rutaDeOperacion, type ExtractoCuenta, type Operacion } from "../lib/operaciones";
import { useToast } from "../lib/toast";
import { NuevoMovimiento, NuevoTraspaso } from "./DialogosTesoreria";
import { Enlace } from "./Enlace";

/** Lo que ha entrado y salido de una cuenta bancaria en un periodo, con el saldo que deja cada movimiento. */
export function ExtractoDeCuenta({ cuentaId, activa, onCambio }: { cuentaId: string; activa: boolean; onCambio: () => void }) {
  const toast = useToast();
  const [desde, setDesde] = useState(() => inicioDeMes(hoyIso()));
  const [hasta, setHasta] = useState(hoyIso());
  const [e, setE] = useState<ExtractoCuenta | null>(null);
  const [error, setError] = useState("");
  const [dialogo, setDialogo] = useState<"traspaso" | "movimiento" | null>(null);
  const cargar = useCallback(() => {
    let vigente = true;
    const q = new URLSearchParams({ ...(desde && { desde }), ...(hasta && { hasta }) });
    api.get<ExtractoCuenta>(`${RUTA_CUENTAS}/${cuentaId}/movimientos?${q}`).then((x) => { if (vigente) { setE(x?.movimientos ? x : null); setError(""); } }).catch((x: Error) => vigente && setError(x.message));
    return () => { vigente = false; };
  }, [cuentaId, desde, hasta]);
  useEffect(cargar, [cargar]);
  const hecho = (o: Operacion) => { setDialogo(null); toast(`${o.numero} registrado.`, "ok"); cargar(); onCambio(); };
  const concepto = ({ operacion: o, importe }: ExtractoCuenta["movimientos"][number]) =>
    [o.tipo === "Traspaso" ? (importe < 0 ? `A ${o.destino ?? ""}` : `De ${o.cuenta ?? ""}`) : o.tercero, o.documentos.join(", ") || (o.tipo !== "Traspaso" && o.concepto), o.referencia].filter(Boolean).join(" · ");
  return (
    <>
      <div className="acciones-lista filtros-lista">
        <label className="entre-fechas">Desde <input type="date" value={desde} onChange={(x) => setDesde(x.target.value)} /></label>
        <label className="entre-fechas">Hasta <input type="date" value={hasta} onChange={(x) => setHasta(x.target.value)} /></label>
        {activa && gestiona("Traspaso") && (
          <>
            <button type="button" className="btn small secondary" onClick={() => setDialogo("traspaso")}>+ Traspaso</button>
            <button type="button" className="btn small secondary" onClick={() => setDialogo("movimiento")}>+ Movimiento directo</button>
          </>
        )}
      </div>
      {error && <p className="aviso error" role="alert">{error}</p>}
      {!e && !error && <p className="muted">Cargando…</p>}
      {e && (
        <div className="tabla-desplazable">
          <table className="tabla-ficha" aria-label="Movimientos de la cuenta">
            <thead><tr><th>Fecha</th><th>Movimiento</th><th>Detalle</th><th className="num">Entrada</th><th className="num">Salida</th><th className="num">Saldo</th></tr></thead>
            <tbody>
              <tr><td colSpan={5}>Saldo anterior</td><td className="num" data-titulo="Saldo">{eur(e.saldoAnterior)}</td></tr>
              {e.movimientos.map((m) => (
                <tr key={`${m.operacion.id}-${m.importe}`}>
                  <td data-titulo="Fecha">{fecha(m.operacion.fecha)}</td>
                  <td data-titulo="Movimiento"><div><Enlace a={rutaDeOperacion(m.operacion)} className="mono entero">{m.operacion.numero}</Enlace><span className="dato-menor">{nombreTipo(m.operacion.tipo)}</span></div></td>
                  <td data-titulo="Detalle">{concepto(m)}</td>
                  <td data-titulo="Entrada" className="num">{m.importe > 0 ? eur(m.importe) : ""}</td>
                  <td data-titulo="Salida" className="num">{m.importe < 0 ? eur(-m.importe) : ""}</td>
                  <td data-titulo="Saldo" className="num">{eur(m.saldo)}</td>
                </tr>
              ))}
            </tbody>
            <tfoot><tr><td colSpan={3}><strong>Saldo final</strong></td><td className="num"><strong>{eur(e.entradas)}</strong></td><td className="num"><strong>{eur(Math.abs(e.salidas))}</strong></td><td className="num"><strong>{eur(e.saldoFinal)}</strong></td></tr></tfoot>
          </table>
        </div>
      )}
      {dialogo === "traspaso" && <NuevoTraspaso cuentaId={cuentaId} onCerrar={() => setDialogo(null)} onHecho={hecho} />}
      {dialogo === "movimiento" && <NuevoMovimiento cuentaId={cuentaId} onCerrar={() => setDialogo(null)} onHecho={hecho} />}
    </>
  );
}
