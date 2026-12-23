import { useEffect, useMemo, useState } from "react";
import { impedimentoFacturar, numeroDe, type AlbaranVenta, type LineaAlbaran, type ResumenAlbaran } from "../lib/albaranesVenta";
import { api } from "../lib/cliente";
import type { FormaPago } from "../lib/formasPago";
import { cantidad, eur, eurPrecio, fecha } from "../lib/format";
import { hoyIso } from "../lib/hoy";
import { redondear } from "../lib/redondeo";
import type { useControlRiesgo } from "./ControlRiesgo";
import { Campo } from "./Ficha";
import { Modal } from "./Modal";

type AFacturar = Pick<ResumenAlbaran, "id" | "numeroCompleto" | "fecha" | "clienteId" | "clienteNombre" | "estado" | "basePendiente" | "referencia">;
export interface FacturaHecha { id: string; numeroCompleto: string; total: number }

interface Props {
  albaranes: AFacturar[];
  /** El control de riesgo de la pantalla: el aviso sigue a la vista cuando esto se cierra. */
  riesgo: ReturnType<typeof useControlRiesgo>;
  onHecha: (factura: FacturaHecha) => void;
  onCerrar: () => void;
}

/** Una sola factura con lo que queda por facturar de uno o varios albaranes del mismo cliente, o con una parte. */
export function FacturarAlbaranes({ albaranes, riesgo, onHecha, onCerrar }: Props) {
  const enOrden = useMemo(() => [...albaranes].sort((a, b) => a.fecha.localeCompare(b.fecha) || a.numeroCompleto.localeCompare(b.numeroCompleto)), [albaranes]);
  const [dia, setDia] = useState(hoyIso);
  const [formaPagoId, setFormaPagoId] = useState("");
  const [serie, setSerie] = useState("");
  const [referencia, setReferencia] = useState("");
  const [observaciones, setObservaciones] = useState("");
  const [formas, setFormas] = useState<FormaPago[]>([]);
  const [series, setSeries] = useState<{ tipoDocumento: string; ejercicio: number; prefijo: string }[]>([]);
  const [parte, setParte] = useState(false);
  const [lineas, setLineas] = useState<{ albaran: AlbaranVenta; linea: LineaAlbaran }[] | null>(null);
  const [escrito, setEscrito] = useState<Record<string, string>>({});
  const ids = enOrden.map((a) => a.id).join(",");

  useEffect(() => {
    api.get<FormaPago[]>("/formas-pago?uso=cobros").then((l) => setFormas(Array.isArray(l) ? l : [])).catch(() => undefined);
    api.get<typeof series>("/series").then((l) => setSeries(Array.isArray(l) ? l : [])).catch(() => undefined);
  }, []);
  useEffect(() => {
    if (!parte) return;
    let vigente = true;
    void Promise.all(ids.split(",").map((id) => api.get<AlbaranVenta>(`/albaranes-venta/${id}`)))
      .then((l) => vigente && setLineas(l.flatMap((albaran) => albaran.lineas.filter((x) => x.pendienteFacturar > 0).map((linea) => ({ albaran, linea })))))
      .catch(() => vigente && setLineas([]));
    return () => {
      vigente = false;
    };
  }, [parte, ids]);

  const deFactura = [...new Set(series.filter((s) => s.tipoDocumento === "Factura" && s.ejercicio === Number(dia.slice(0, 4))).map((s) => s.prefijo))];
  const ahora = (l: LineaAlbaran) => (l.id in escrito ? numeroDe(escrito[l.id]) ?? 0 : l.pendienteFacturar);
  const baseDe = (l: LineaAlbaran) => redondear(ahora(l) * (l.precioUnitario ?? 0) * (1 - l.porcentajeDescuento / 100));
  const base = parte && lineas ? lineas.reduce((t, x) => t + baseDe(x.linea), 0) : enOrden.reduce((t, a) => t + a.basePendiente, 0);

  // Una factura recapitulativa solo reúne operaciones de un mismo mes natural (art. 13 del Reglamento de facturación).
  const meses = new Set(enOrden.map((a) => a.fecha.slice(0, 7))).size;

  async function facturar() {
    const no = impedimentoFacturar(enOrden);
    if (no) throw new Error(no);
    const deMas = parte && lineas?.find((x) => ahora(x.linea) > x.linea.pendienteFacturar || ahora(x.linea) < 0);
    if (deMas) throw new Error(`De «${deMas.linea.descripcion}» quedan ${cantidad(deMas.linea.pendienteFacturar)} por facturar en ${deMas.albaran.numeroCompleto}.`);
    const cuerpo = {
      albaranIds: enOrden.map((a) => a.id), fechaEmision: dia || null, formaPagoId: formaPagoId || null, serie: serie || null, referencia: referencia.trim() || null, observaciones: observaciones.trim() || null,
      lineas: parte && lineas ? lineas.filter((x) => ahora(x.linea) > 0).map((x) => ({ lineaAlbaranId: x.linea.id, cantidad: ahora(x.linea) })) : null,
    };
    if (cuerpo.lineas?.length === 0) throw new Error("Indica qué se factura.");
    await riesgo.ejecutar((cabeceras) => api.post<FacturaHecha>("/albaranes-venta/facturar", cuerpo, cabeceras), onHecha);
  }

  return (
    <Modal titulo={enOrden.length === 1 ? `Facturar ${enOrden[0].numeroCompleto}` : `Facturar ${enOrden.length} albaranes`} textoGuardar="Emitir factura" ancho={860} onGuardar={facturar} onCerrar={onCerrar}>
      <p><strong>{enOrden[0].clienteNombre}</strong></p>
      <div className="rejilla">
        <Campo etiqueta="Fecha de la factura" id="fa_fecha" obligatorio><input id="fa_fecha" type="date" value={dia} onChange={(e) => setDia(e.target.value)} /></Campo>
        <Campo etiqueta="Forma de pago" id="fa_forma" ancho={deFactura.length > 1 ? 2 : 4}>
          <select id="fa_forma" value={formaPagoId} onChange={(e) => setFormaPagoId(e.target.value)}>
            <option value="">La del cliente</option>
            {formas.filter((f) => f.activo).map((f) => <option key={f.id} value={f.id}>{f.nombre}</option>)}
          </select>
        </Campo>
        {deFactura.length > 1 && (
          <Campo etiqueta="Serie" id="fa_serie">
            <select id="fa_serie" value={serie} onChange={(e) => setSerie(e.target.value)}>
              <option value="">La del cliente</option>
              {deFactura.map((s) => <option key={s} value={s}>{s}</option>)}
            </select>
          </Campo>
        )}
        <Campo etiqueta="Referencia" id="fa_ref"><input id="fa_ref" maxLength={100} value={referencia} onChange={(e) => setReferencia(e.target.value)} /></Campo>
        <Campo etiqueta="Observaciones" id="fa_obs" ancho={4}><input id="fa_obs" value={observaciones} onChange={(e) => setObservaciones(e.target.value)} /></Campo>
      </div>
      <p className="nota-campo">La referencia y las observaciones que no escribas son las de los albaranes.</p>
      <label className="casilla"><input type="checkbox" checked={parte} onChange={(e) => setParte(e.target.checked)} />Facturar solo una parte</label>
      {meses > 1 && <p className="aviso" role="note">Hay entregas de {meses} meses distintos. Una factura solo puede reunir las de un mismo mes natural: factura las de cada mes por separado.</p>}
      <div className="tabla-desplazable">
        {parte ? lineas === null ? <p className="muted">Cargando…</p> : (
          <table className="tabla-ficha tabla-lineas" aria-label="Lo que se factura">
            <thead><tr><th>Albarán</th><th>Artículo</th><th className="num">Por facturar</th><th className="num">Se factura</th><th className="num">Precio</th><th className="num">Base</th></tr></thead>
            <tbody>
              {lineas.map(({ albaran, linea: l }) => (
                <tr key={l.id}>
                  <td data-titulo="Albarán" className="mono entero">{albaran.numeroCompleto}</td>
                  <td data-titulo="Artículo">{l.descripcion}</td>
                  <td data-titulo="Por facturar" className="num">{cantidad(l.pendienteFacturar)}</td>
                  <td data-titulo="Se factura" className="num">
                    <input type="number" step="any" min={0} max={l.pendienteFacturar} className="num" aria-label={`Cuánto se factura de ${l.descripcion} del ${albaran.numeroCompleto}`}
                      value={l.id in escrito ? escrito[l.id] : l.pendienteFacturar} onChange={(e) => setEscrito((x) => ({ ...x, [l.id]: e.target.value }))} />
                  </td>
                  <td data-titulo="Precio" className="num">{eurPrecio(l.precioUnitario, 6)}{l.porcentajeDescuento > 0 && <span className="dato-menor">−{cantidad(l.porcentajeDescuento)} %</span>}</td>
                  <td data-titulo="Base" className="num">{eur(baseDe(l))}</td>
                </tr>
              ))}
              <tr className="fila-total"><td colSpan={5}>Base imponible</td><td className="num">{eur(base)}</td></tr>
            </tbody>
          </table>
        ) : (
          <table className="tabla-ficha" aria-label="Albaranes que se facturan">
            <thead><tr><th>Albarán</th><th>Fecha</th><th>Referencia</th><th className="num">Por facturar</th></tr></thead>
            <tbody>
              {enOrden.map((a) => (
                <tr key={a.id}><td data-titulo="Albarán" className="mono">{a.numeroCompleto}</td><td data-titulo="Fecha">{fecha(a.fecha)}</td><td data-titulo="Referencia">{a.referencia}</td><td data-titulo="Por facturar" className="num">{eur(a.basePendiente)}</td></tr>
              ))}
              <tr className="fila-total"><td colSpan={3}>Base imponible</td><td className="num">{eur(base)}</td></tr>
            </tbody>
          </table>
        )}
      </div>
    </Modal>
  );
}
