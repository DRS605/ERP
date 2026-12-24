import { useCallback, useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { fecha } from "../lib/format";
import { ESTADOS_IVA, nombreMedio, plazoIva, tieneRemedio, type IvaImpagado, type ReclamacionCobro } from "../lib/ivaImpagados";
import { dineroEn, importeEn } from "../lib/moneda";
import { sesion } from "../lib/sesion";
import { useToast } from "../lib/toast";
import { Confirmacion } from "./BajaTercero";
import { Enlace } from "./Enlace";
import { Campo } from "./Ficha";
import { Modal } from "./Modal";
import { ReclamarCobro } from "./ReclamarCobro";
import { RecuperarIva } from "./RecuperarIva";
import { leerImporte } from "./RiesgoCliente";

/** Qué se puede hacer con el IVA de una factura sin cobrar: hasta cuándo, qué falta, lo que se le ha reclamado y lo que está avalado. */
export function DetalleIvaImpagado({ dato: d, onCambio }: { dato: IvaImpagado; onCambio: () => void }) {
  const toast = useToast();
  const { dinero } = dineroEn(d.divisa);
  const puede = sesion.tienePermiso("factura.emitir");
  const [abierto, setAbierto] = useState<"reclamar" | "recuperar" | "garantia" | null>(null);
  const [quitando, setQuitando] = useState<ReclamacionCobro | null>(null);
  const s = d.situacion;
  const e = ESTADOS_IVA[s.estado];
  const hecho = () => { setAbierto(null); setQuitando(null); onCambio(); };
  const remedio = tieneRemedio(s.estado);
  // Las que han servido para recuperarlo se quedan.
  const seQuitan = puede && remedio;
  return (
    <>
      <p className="situacion-iva">
        <span className={`pill ${e.clase}`}>{e.nombre}</span>
        {s.cuota > 0 && <span><strong>{dinero(s.cuota)}</strong> de IVA{s.porConcurso && ", por su concurso"}</span>}
        {plazoIva(s) && <span>{plazoIva(s)}</span>}
        {s.motivo && <span className="muted">{s.motivo}</span>}
      </p>
      {s.tramos.length > 1 && (
        <div className="tabla-desplazable">
          <table className="tabla-ficha" aria-label="El IVA de cada vencimiento">
            <thead><tr><th>Vencía</th><th className="num">{`${importeEn(d.divisa)} sin cobrar`}</th><th>Recuperable desde</th><th>Hasta</th><th>Situación</th></tr></thead>
            <tbody>
              {s.tramos.map((t, i) => (
                <tr key={i}>
                  <td data-titulo="Vencía">{fecha(t.vence)}</td><td data-titulo="Sin cobrar" className="num">{dinero(t.importe)}</td><td data-titulo="Desde">{t.desde && fecha(t.desde)}</td><td data-titulo="Hasta">{fecha(t.hasta)}</td>
                  <td data-titulo="Situación"><span className={`pill ${ESTADOS_IVA[t.estado].clase}`}>{ESTADOS_IVA[t.estado].nombre}</span></td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
      {d.reclamaciones.length > 0 && (
        <div className="tabla-desplazable">
          <table className="tabla-ficha" aria-label="Reclamaciones">
            <thead><tr><th>Fecha</th><th>Reclamado con</th><th>Referencia</th>{seQuitan && <th />}</tr></thead>
            <tbody>
              {d.reclamaciones.map((r) => (
                <tr key={r.id}>
                  <td data-titulo="Fecha">{fecha(r.fecha)}</td><td data-titulo="Reclamado con">{nombreMedio(r.medio)}{r.notas && <span className="dato-menor">{r.notas}</span>}</td><td data-titulo="Referencia" className="mono">{r.referencia}</td>
                  {seQuitan && <td className="acciones-fila"><button type="button" className="btn small terciario peligro" onClick={() => setQuitando(r)}>Quitar</button></td>}
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
      {d.garantizado > 0 && <p>Avalado o asegurado: <strong>{dinero(d.garantizado)}</strong>. Sin recuperación del IVA de ese importe.</p>}
      {puede && (
        <div className="acciones-saldo">
          {s.estado === "SePuede" && <button type="button" className="btn small" onClick={() => setAbierto("recuperar")}>Recuperar el IVA…</button>}
          {remedio && !s.porConcurso && <button type="button" className="btn small secondary" onClick={() => setAbierto("reclamar")}>{d.esAdministracion ? "Registrar certificado…" : "Registrar reclamación…"}</button>}
          {(remedio || d.garantizado > 0) && <button type="button" className="btn small secondary" onClick={() => setAbierto("garantia")}>Parte avalada o asegurada…</button>}
        </div>
      )}
      {abierto === "reclamar" && <ReclamarCobro facturas={[d]} onHecho={hecho} onCerrar={() => setAbierto(null)} />}
      {abierto === "recuperar" && <RecuperarIva facturas={[d]} onHecho={hecho} onCerrar={() => setAbierto(null)} />}
      {abierto === "garantia" && <ParteGarantizada dato={d} onHecho={hecho} onCerrar={() => setAbierto(null)} />}
      {quitando && (
        <Confirmacion titulo="Quitar la reclamación" textoAceptar="Quitar" peligro onCancelar={() => setQuitando(null)}
          onAceptar={async () => { await api.del(`/iva-impagados/${d.facturaId}/reclamaciones/${quitando.id}`); toast("Reclamación eliminada.", "ok"); hecho(); }}>
          {nombreMedio(quitando.medio)}, del {fecha(quitando.fecha)}{quitando.referencia && `, con la referencia ${quitando.referencia}`}.
        </Confirmacion>
      )}
    </>
  );
}

function ParteGarantizada({ dato: d, onHecho, onCerrar }: { dato: IvaImpagado; onHecho: () => void; onCerrar: () => void }) {
  const toast = useToast();
  const [importe, setImporte] = useState(d.garantizado ? String(d.garantizado).replace(".", ",") : "");
  async function guardar() {
    const n = importe.trim() === "" ? 0 : leerImporte(importe);
    if (Number.isNaN(n)) throw new Error("Indica un importe.");
    await api.put(`/iva-impagados/${d.facturaId}/garantizado`, { importe: n });
    toast("Guardado.", "ok");
    onHecho();
  }
  return (
    <Modal titulo={`Importe avalado o asegurado de la ${d.numero}`} onGuardar={guardar} onCerrar={onCerrar}>
      <p>Deuda: {dineroEn(d.divisa).dinero(d.pendiente)}. El importe cubierto por aval, hipoteca o seguro de crédito no permite recuperar el IVA.</p>
      <div className="rejilla"><Campo etiqueta={importeEn(d.divisa)} id="pg_importe" ancho={3}><input id="pg_importe" className="num" inputMode="decimal" value={importe} onChange={(e) => setImporte(e.target.value)} /></Campo></div>
    </Modal>
  );
}

/** En la factura, qué pasa con su IVA si no la han pagado. Solo sale cuando está vencida o el cliente está en concurso. */
export function IvaDeLaFactura({ facturaId, version, onCambio }: { facturaId: string; version: unknown; onCambio: () => void }) {
  const [dato, setDato] = useState<IvaImpagado | null>(null);
  const leer = useCallback(() => {
    let vigente = true;
    api.get<IvaImpagado | undefined>(`/iva-impagados/${facturaId}`).then((d) => vigente && setDato(d?.situacion ? d : null)).catch(() => vigente && setDato(null));
    return () => { vigente = false; };
  }, [facturaId]);
  // eslint-disable-next-line react-hooks/exhaustive-deps
  useEffect(leer, [leer, version]);
  if (!dato || dato.situacion.motivo === "Sin IVA recuperable.") return null;
  return (
    <section aria-label="El IVA de las facturas impagadas">
      <div className="cabecera-cobros"><h3 className="seccion-ficha">El IVA de las facturas impagadas</h3><Enlace a="/iva-impagados">Todas las impagadas</Enlace></div>
      <DetalleIvaImpagado dato={dato} onCambio={onCambio} />
    </section>
  );
}
