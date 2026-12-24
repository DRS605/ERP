import { useMemo, useState } from "react";
import { api } from "../lib/cliente";
import { CAUSAS_RECTIFICACION, type CausaRectificacion } from "../lib/facturas";
import { cantidad } from "../lib/format";
import { ContextoMoneda, dineroEn, monedaDe } from "../lib/moneda";
import type { Almacen } from "../lib/movimientosStock";
import { usePrevisto } from "../lib/previsto";
import {
  cuerpoAbonoReclamacion, cuerpoReposicion, formularioAbonoReclamacion, formularioReposicion, pendientesDe, type AbonoReclamacionPrevisto, type FormularioAbonoReclamacion, type FormularioReposicion, type ReclamacionCompensada,
  type ReclamacionVenta,
} from "../lib/reclamacionesVenta";
import { redondear } from "../lib/redondeo";
import { useSeriesDeFactura } from "../lib/series";
import type { Transportista } from "../lib/transportistas";
import { Enlace } from "./Enlace";
import { Campo } from "./Ficha";
import { Modal } from "./Modal";
import { TotalesFactura } from "./TotalesFactura";

interface Props { reclamacion: ReclamacionVenta; onCerrar: () => void; onHecho: (hecha: ReclamacionCompensada) => void }

/** Por qué baja lo que se le cobró, de las causas que valen para una reclamación en la que se queda con la mercancía. */
const CAUSAS: CausaRectificacion[] = ["CambioDePrecio", "DescuentoPosterior", "ErrorImporte", "Otra"];

/** Abona lo que se le reconoció: con una rectificativa de las facturas en las que va o, si aún no se le ha facturado, en su albarán. */
export function AbonarReclamacion({ reclamacion: r, onCerrar, onHecho }: Props) {
  const moneda = useMemo(() => monedaDe(r), [r]);
  const { dinero } = dineroEn(r.divisa);
  const [form, setForm] = useState<FormularioAbonoReclamacion>(formularioAbonoReclamacion);
  const poner = (cambio: Partial<FormularioAbonoReclamacion>) => setForm((f) => ({ ...f, ...cambio }));
  const series = useSeriesDeFactura(form.fecha, "Rectificativa");
  const pendientes = pendientesDe(r, "Abono");
  const cuerpo = cuerpoAbonoReclamacion(form, r);
  const { prevista, error, alDia } = usePrevisto<AbonoReclamacionPrevisto>(`/reclamaciones-venta/${r.id}/abonar/prever`, cuerpo.lineas.length > 0 ? cuerpo : null, (p) => Array.isArray(p?.rectificativas));
  const conFactura = (prevista?.rectificativas.length ?? 0) > 0;

  async function abonar() {
    if (cuerpo.lineas.length === 0) throw new Error("Escribe cuánto se abona.");
    if (conFactura && form.causa === "Otra" && !form.motivo.trim()) throw new Error("Explica por qué se corrige la factura.");
    onHecho(await api.post<ReclamacionCompensada>(`/reclamaciones-venta/${r.id}/abonar`, cuerpo));
  }

  return (
    <ContextoMoneda.Provider value={moneda}>
      <Modal titulo={`Abonar ${r.numeroCompleto}`} ancho={860} textoGuardar="Abonar" onGuardar={abonar} onCerrar={onCerrar}>
        <div className="tabla-desplazable">
          <table className="tabla-ficha tabla-lineas" aria-label="Lo que se abona">
            <thead><tr><th>Artículo</th><th>Salió con</th><th className="num">Falta por abonar</th><th className="num">Se abona, sin impuestos</th></tr></thead>
            <tbody>
              {pendientes.map((l) => (
                <tr key={l.id}>
                  <td data-titulo="Artículo">{l.descripcion}</td>
                  <td data-titulo="Salió con" className="mono">{l.albaranNumero ?? l.facturaNumero}</td>
                  <td data-titulo="Falta por abonar" className="num">{dinero(l.importePendiente)}</td>
                  <td data-titulo="Se abona, sin impuestos" className="num">
                    <input type="number" step="0.01" min={0} max={l.importePendiente} className="num" aria-label={`Cuánto se abona de ${l.descripcion}`} value={form.importes[l.id] ?? String(l.importePendiente)}
                      onChange={(e) => poner({ importes: { ...form.importes, [l.id]: e.target.value } })} />
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
        {conFactura && (
          <div className="rejilla">
            <Campo etiqueta="Fecha" id="ar_fecha"><input id="ar_fecha" type="date" value={form.fecha} onChange={(e) => poner({ fecha: e.target.value })} /></Campo>
            <Campo etiqueta="Por qué se corrige la factura" id="ar_causa" ancho={4}>
              <select id="ar_causa" value={form.causa} onChange={(e) => poner({ causa: e.target.value as CausaRectificacion })}>
                {CAUSAS_RECTIFICACION.filter((c) => CAUSAS.includes(c.valor)).map((c) => <option key={c.valor} value={c.valor}>{c.nombre}</option>)}
              </select>
            </Campo>
            <Campo etiqueta="Explicación en la rectificativa" id="ar_motivo" ancho={series.length > 1 ? 4 : 6} obligatorio={form.causa === "Otra"}><input id="ar_motivo" maxLength={300} value={form.motivo} onChange={(e) => poner({ motivo: e.target.value })} /></Campo>
            {series.length > 1 && (
              <Campo etiqueta="Serie" id="ar_serie">
                <select id="ar_serie" value={form.serie} onChange={(e) => poner({ serie: e.target.value })}>
                  <option value="">La del cliente</option>
                  {series.map((s) => <option key={s} value={s}>{s}</option>)}
                </select>
              </Campo>
            )}
          </div>
        )}
        {error && <p className="aviso error" role="alert">{error}</p>}
        {prevista?.enAlbaranes.map((a) => (
          <p key={a.albaranId} className="aviso" role="note">
            El albarán <Enlace a={`/albaranes/${a.albaranId}`} className="mono entero">{a.numero}</Enlace> aún no se ha facturado: se le descuentan ahí {dinero(a.importe)}, y su factura saldrá ya con ellos de menos.
          </p>
        ))}
        {prevista?.rectificativas.map((x) => (
          <section key={x.facturas.join()} className="abono-previsto" aria-label={`Rectificativa de ${x.facturas.join(", ")}`}>
            <h3 className="seccion-ficha">Rectifica {x.facturas.length === 1 ? "la factura" : "las facturas"} <span className="mono">{x.facturas.join(", ")}</span></h3>
            <table className={`tabla-ficha tabla-lineas${alDia ? "" : " calculando"}`} aria-label={`Líneas de la rectificativa de ${x.facturas.join(", ")}`}>
              <tbody>{x.prevista.lineas.map((l, i) => <tr key={i}><td data-titulo="Descripción">{l.descripcion}</td><td data-titulo="Base" className="num">{dinero(l.base)}</td></tr>)}</tbody>
            </table>
            <TotalesFactura base={x.prevista.importes.base} impuestos={x.prevista.impuestos} cuota={x.prevista.importes.iva} recargo={x.prevista.importes.recargo} porcentajeIrpf={0} retencion={x.prevista.importes.retencion}
              total={x.prevista.importes.total} calculando={!alDia} />
            {x.prevista.avisos.map((a) => <p key={a} className="aviso" role="note">{a}</p>)}
          </section>
        ))}
        {prevista && prevista.rectificativas.length > 1 && (
          <p className="nota-totales">Salen {prevista.rectificativas.length} rectificativas, que suman <strong>{dinero(redondear(prevista.rectificativas.reduce((t, x) => t + x.prevista.importes.total, 0)))}</strong>: sus facturas no se pueden corregir juntas.</p>
        )}
        {conFactura && <p className="nota-corregida">Se descuenta de lo que le falte por pagar de {prevista?.rectificativas.length === 1 && prevista.rectificativas[0].facturas.length === 1 ? "esa factura" : "esas facturas"}, y lo demás queda a su favor.</p>}
      </Modal>
    </ContextoMoneda.Provider>
  );
}

/** Le vuelve a mandar lo que se le reconoció, con un albarán que no se le cobra. */
export function ReponerReclamacion({ reclamacion: r, onCerrar, onHecho, almacenes, transportistas }: Props & { almacenes: Almacen[]; transportistas: Transportista[] }) {
  const [form, setForm] = useState<FormularioReposicion>(formularioReposicion);
  const poner = (cambio: Partial<FormularioReposicion>) => setForm((f) => ({ ...f, ...cambio }));
  const elegibles = almacenes.filter((a) => a.sirveVentas !== false && !a.bloqueado && a.tipo !== "Transito");

  async function reponer() {
    const cuerpo = cuerpoReposicion(form, r);
    if (cuerpo.lineas.length === 0) throw new Error("Escribe cuánto se le manda.");
    onHecho(await api.post<ReclamacionCompensada>(`/reclamaciones-venta/${r.id}/reponer`, cuerpo));
  }

  return (
    <Modal titulo={`Reponer ${r.numeroCompleto}`} ancho={760} textoGuardar="Hacer el albarán" onGuardar={reponer} onCerrar={onCerrar}>
      <div className="tabla-desplazable">
        <table className="tabla-ficha tabla-lineas" aria-label="Lo que se repone">
          <thead><tr><th>Artículo</th><th className="num">Falta por mandar</th><th className="num">Se manda</th><th>Lote</th></tr></thead>
          <tbody>
            {pendientesDe(r, "Reposicion").map((l) => (
              <tr key={l.id}>
                <td data-titulo="Artículo">{l.descripcion}</td>
                <td data-titulo="Falta por mandar" className="num">{cantidad(l.cantidadPendiente)}</td>
                <td data-titulo="Se manda" className="num">
                  <input type="number" step="any" min={0} max={l.cantidadPendiente} className="num" aria-label={`Cuánto se manda de ${l.descripcion}`} value={form.cantidades[l.id] ?? String(l.cantidadPendiente)}
                    onChange={(e) => poner({ cantidades: { ...form.cantidades, [l.id]: e.target.value } })} />
                </td>
                <td data-titulo="Lote"><input className="mono" maxLength={80} placeholder="Automático" aria-label={`Lote de ${l.descripcion}`} value={form.lotes[l.id] ?? ""} onChange={(e) => poner({ lotes: { ...form.lotes, [l.id]: e.target.value } })} /></td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      <div className="rejilla">
        <Campo etiqueta="Fecha" id="rp_fecha"><input id="rp_fecha" type="date" value={form.fecha} onChange={(e) => poner({ fecha: e.target.value })} /></Campo>
        {elegibles.length > 1 && (
          <Campo etiqueta="Almacén" id="rp_almacen">
            <select id="rp_almacen" value={form.almacenId} onChange={(e) => poner({ almacenId: e.target.value })}>
              <option value="">De donde lo haya</option>
              {elegibles.map((a) => <option key={a.id} value={a.id}>{a.nombre}</option>)}
            </select>
          </Campo>
        )}
        <Campo etiqueta="Transportista" id="rp_transportista">
          <select id="rp_transportista" value={form.transportistaId} onChange={(e) => poner({ transportistaId: e.target.value })}>
            <option value="">El del cliente</option>
            {transportistas.map((t) => <option key={t.id} value={t.id}>{t.nombre}</option>)}
          </select>
        </Campo>
        <Campo etiqueta="Observaciones que salen en el albarán" id="rp_obs" ancho={6}><input id="rp_obs" maxLength={1000} value={form.observaciones} onChange={(e) => poner({ observaciones: e.target.value })} /></Campo>
      </div>
      <label className="casilla"><input type="checkbox" checked={form.soloSiHay} onChange={(e) => poner({ soloSiHay: e.target.checked })} /> Solo si hay bastante en el almacén</label>
      <p className="nota-corregida">El albarán sale sin precios y no se factura.</p>
    </Modal>
  );
}
