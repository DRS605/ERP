import { useMemo, useState } from "react";
import { api } from "../lib/cliente";
import { cuerpoAbono, formularioAbono, type AbonoPrevisto, type DevolucionAbonada, type DevolucionVenta, type FormularioAbono } from "../lib/devolucionesVenta";
import { cantidad } from "../lib/format";
import { ContextoMoneda, dineroEn, importeEn, type MonedaEnUso } from "../lib/moneda";
import { usePrevisto } from "../lib/previsto";
import { useSeriesElegibles } from "../lib/series";
import { Campo } from "./Ficha";
import { CampoSerie } from "./SelectorSerie";
import { Modal } from "./Modal";
import { TotalesFactura } from "./TotalesFactura";

interface Props {
  devolucion: DevolucionVenta;
  onHecho: (abonada: DevolucionAbonada) => void;
  onCerrar: () => void;
}

/** Le abona al cliente lo que ha devuelto y ya tenía facturado: sale una rectificativa, o varias si sus facturas no se pueden corregir juntas. Antes se ve qué sale. */
export function AbonarDevolucion({ devolucion: d, onHecho, onCerrar }: Props) {
  const [form, setForm] = useState<FormularioAbono>(formularioAbono);
  const poner = (cambio: Partial<FormularioAbono>) => setForm((f) => ({ ...f, ...cambio }));
  const pendientes = d.lineas.filter((l) => l.porAbonar > 0);
  const cuerpo = cuerpoAbono(form, d);
  const deMas = pendientes.find((l) => (Number(form.cantidades[l.id]) || 0) > l.porAbonar);
  // El motivo y la serie no cambian los importes: no se vuelve a calcular con cada letra.
  const { prevista, error, alDia } = usePrevisto<AbonoPrevisto>(`/devoluciones-venta/${d.id}/abonar/prever`, cuerpo.lineas.length > 0 && !deMas ? { ...cuerpo, motivo: null } : null, (p) => !!p?.rectificativas);
  const moneda = useMemo<MonedaEnUso>(() => ({ divisa: d.divisa, aplicado: d.cambio }), [d]);
  const { dinero } = dineroEn(d.divisa);
  const elegibles = useSeriesElegibles("Rectificativa", { suya: prevista?.rectificativas[0]?.prevista.serie });
  const total = prevista?.rectificativas.reduce((t, r) => t + r.prevista.importes.total, 0) ?? 0;

  async function abonar() {
    if (cuerpo.lineas.length === 0) throw new Error("Indica la cantidad a abonar de alguna línea.");
    if (deMas) throw new Error(`«${deMas.descripcion}»: quedan ${cantidad(deMas.porAbonar)} pendientes de abonar.`);
    onHecho(await api.post<DevolucionAbonada>(`/devoluciones-venta/${d.id}/abonar`, cuerpo));
  }

  return (
    <ContextoMoneda.Provider value={moneda}>
      <Modal titulo={`Abonar ${d.numeroCompleto}`} ancho={860} textoGuardar={(prevista?.rectificativas.length ?? 0) > 1 ? "Emitir las rectificativas" : "Emitir la rectificativa"} onGuardar={abonar} onCerrar={onCerrar}>
        <div className="tabla-desplazable">
          <table className="tabla-ficha tabla-lineas" aria-label="Líneas a abonar">
            <thead><tr><th>Artículo</th><th>Entregado con</th><th className="num">Pendiente de abonar</th><th className="num">A abonar</th></tr></thead>
            <tbody>
              {pendientes.map((l) => (
                <tr key={l.id}>
                  <td data-titulo="Artículo">{l.descripcion}</td>
                  <td data-titulo="Entregado con" className="mono">{l.facturaNumero ?? l.albaranNumero}</td>
                  <td data-titulo="Pendiente de abonar" className="num">{cantidad(l.porAbonar)}</td>
                  <td data-titulo="A abonar" className="num">
                    <input type="number" step="any" min={0} max={l.porAbonar} className="num" aria-label={`Cantidad a abonar de ${l.descripcion}`} value={form.cantidades[l.id] ?? String(l.porAbonar)}
                      onChange={(e) => poner({ cantidades: { ...form.cantidades, [l.id]: e.target.value } })} />
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
        <div className="rejilla">
          <Campo etiqueta="Fecha" id="ad_fecha"><input id="ad_fecha" type="date" value={form.fecha} onChange={(e) => poner({ fecha: e.target.value })} /></Campo>
          <Campo etiqueta={d.divisa === "EUR" ? "Descuento, sin impuestos" : `Descuento, ${importeEn(d.divisa).toLowerCase()} sin impuestos`} id="ad_gastos">
            <input id="ad_gastos" type="number" step="0.01" min={0} className="num" value={form.gastos} onChange={(e) => poner({ gastos: e.target.value })} />
          </Campo>
          <Campo etiqueta="Concepto" id="ad_concepto"><input id="ad_concepto" maxLength={200} disabled={!Number(form.gastos)} value={Number(form.gastos) ? form.conceptoGastos : ""} onChange={(e) => poner({ conceptoGastos: e.target.value })} /></Campo>
          <Campo etiqueta="Explicación en la rectificativa" id="ad_motivo" ancho={6}><input id="ad_motivo" maxLength={300} value={form.motivo} onChange={(e) => poner({ motivo: e.target.value })} /></Campo>
          <CampoSerie id="ad_serie" elegibles={elegibles} valor={form.serie} onCambio={(serie) => poner({ serie })} />
        </div>
        {error && <p className="aviso error" role="alert">{error}</p>}
        {prevista?.sinFacturar.map((l) => <p key={l.lineaId} className="aviso" role="note">{cantidad(l.cantidad)} de «{l.descripcion}»: sin facturar, no procede su abono.</p>)}
        {prevista && prevista.rectificativas.map((r) => (
          <section key={r.facturas.join()} className="abono-previsto" aria-label={`Rectificativa de ${r.facturas.join(", ")}`}>
            <h3 className="seccion-ficha">Rectifica {r.facturas.length === 1 ? "la factura" : "las facturas"} <span className="mono">{r.facturas.join(", ")}</span></h3>
            <table className={`tabla-ficha tabla-lineas${alDia ? "" : " calculando"}`} aria-label={`Líneas de la rectificativa de ${r.facturas.join(", ")}`}>
              <tbody>
                {r.prevista.lineas.map((l, i) => (
                  <tr key={i}>
                    <td data-titulo="Descripción">{l.descripcion}</td>
                    <td data-titulo="Cantidad" className="num">{cantidad(l.cantidad)}</td>
                    <td data-titulo="Base" className="num">{dinero(l.base)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
            <TotalesFactura base={r.prevista.importes.base} impuestos={r.prevista.impuestos} cuota={r.prevista.importes.iva} recargo={r.prevista.importes.recargo} porcentajeIrpf={0} retencion={r.prevista.importes.retencion}
              total={r.prevista.importes.total} calculando={!alDia} />
            {r.prevista.avisos.map((a) => <p key={a} className="aviso" role="note">{a}</p>)}
          </section>
        ))}
        {prevista && prevista.rectificativas.length > 1 && <p className="nota-totales">{prevista.rectificativas.length} rectificativas por <strong>{dinero(total)}</strong>: las facturas no admiten una rectificativa conjunta.</p>}
        {!d.facturarAId && !d.clienteId ? null : <p className="nota-corregida">Se descuenta del importe pendiente de {prevista?.rectificativas.length === 1 && prevista.rectificativas[0].facturas.length === 1 ? "esa factura" : "esas facturas"}, y el resto queda a favor del cliente.</p>}
      </Modal>
    </ContextoMoneda.Provider>
  );
}
