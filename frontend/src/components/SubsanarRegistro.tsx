import { useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { clavesPropuestas, euros, nombreImpuestoAeat, type ClavesDeclaracion, type RegistroDetalle } from "../lib/verifactu";
import { tantoPorCiento } from "../lib/format";
import { Campo } from "./Ficha";
import { Modal } from "./Modal";

const SIN_CLAVES: ClavesDeclaracion = { regimenes: [], regimenesIgic: [], calificaciones: [] };

/** Genera otro registro que corrige lo declarado en este. Lo que consta en la factura (importes, IVA, NIF) no se cambia aquí: se rectifica. */
export function SubsanarRegistro({ detalle, onCerrar, onHecho }: { detalle: RegistroDetalle; onCerrar: () => void; onHecho: (id: string) => void }) {
  const { registro: r, declarado: d } = detalle;
  const [claves, setClaves] = useState<ClavesDeclaracion>(SIN_CLAVES);
  const [descripcion, setDescripcion] = useState(d?.descripcion ?? "");
  const [destinatario, setDestinatario] = useState(d?.destinatario ?? "");
  const [noCensado, setNoCensado] = useState(d?.noCensado ?? false);
  const [partes, setPartes] = useState(() => (d ? clavesPropuestas(d, detalle.actual) : []));
  useEffect(() => { api.get<ClavesDeclaracion>("/tipos-iva/claves").then((c) => setClaves({ ...SIN_CLAVES, ...c })).catch(() => undefined); }, []);

  const cambia = (i: number, cambio: Partial<(typeof partes)[number]>) => setPartes((p) => p.map((x, n) => (n === i ? { ...x, ...cambio } : x)));
  const nifEspanol = !!d && (d.noCensado || /^[A-Z0-9]\d{7}[A-Z0-9]$/.test(d.identificacion ?? ""));
  async function guardar() {
    const hecho = await api.post<{ id: string }>(`/verifactu/registros/${r.id}/subsanar`, d && r.clase === "Alta" ? {
      descripcion: descripcion.trim() === d.descripcion ? null : descripcion.trim() || null,
      destinatario: destinatario.trim() === (d.destinatario ?? "") ? null : destinatario.trim() || null,
      noCensado: noCensado === d.noCensado ? null : noCensado,
      claves: partes.map((p, parte) => ({ parte, ...p })).filter((p, i) => p.claveRegimen !== d.desglose[i].claveRegimen || p.calificacion !== d.desglose[i].calificacion),
    } : {});
    onHecho(hecho.id);
  }

  const anulacion = r.clase === "Anulacion";
  return (
    <Modal titulo={`${anulacion ? "Repetir anulación" : "Subsanar registro"} · ${r.numero}`} textoGuardar="Generar registro" ancho={anulacion ? 520 : 860} onCerrar={onCerrar} onGuardar={guardar}>
      {r.descripcionError && <p className="aviso error" role="note"><span>{r.codigoError && <strong>{r.codigoError} · </strong>}{r.descripcionError}</span></p>}
      {anulacion || !d ? <p>Se genera otro registro de anulación de {r.numero} y queda pendiente de remitir a la AEAT.</p> : (
        <div className="subsanar-registro">
          <div className="rejilla">
            <Campo etiqueta="Descripción" id="sr_descripcion" ancho={6}><textarea id="sr_descripcion" rows={2} maxLength={500} value={descripcion} onChange={(e) => setDescripcion(e.target.value)} /></Campo>
            {d.destinatario !== null && <Campo etiqueta="Destinatario" id="sr_destinatario" ancho={4}><input id="sr_destinatario" maxLength={120} value={destinatario} onChange={(e) => setDestinatario(e.target.value)} /></Campo>}
            {d.destinatario !== null && <Campo etiqueta="Identificación" id="sr_nif" ancho={2}><input id="sr_nif" className="mono" value={d.identificacion ?? ""} readOnly /></Campo>}
          </div>
          {d.destinatario !== null && nifEspanol && <label className="casilla"><input type="checkbox" checked={noCensado} onChange={(e) => setNoCensado(e.target.checked)} /><span>NIF no censado en la AEAT</span></label>}
          <div className="tabla-desplazable">
            <table className="tabla-ficha" aria-label="Desglose">
              <thead><tr><th>Impuesto</th><th className="num">Base</th><th className="num">Tipo</th><th className="num">Cuota</th><th>Clave de régimen</th><th>Calificación</th></tr></thead>
              <tbody>
                {d.desglose.map((x, i) => {
                  const regimenes = x.impuesto === "03" ? claves.regimenesIgic : claves.regimenes;
                  return (
                    <tr key={i}>
                      <td data-titulo="Impuesto">{nombreImpuestoAeat(x.impuesto)}</td>
                      <td data-titulo="Base" className="num">{euros(x.base)}</td>
                      <td data-titulo="Tipo" className="num">{x.tipo === null ? "" : tantoPorCiento(x.tipo)}</td>
                      <td data-titulo="Cuota" className="num">{euros(x.cuota)}</td>
                      <td data-titulo="Clave de régimen">
                        <select aria-label={`Clave de régimen, línea ${i + 1}`} value={partes[i].claveRegimen} onChange={(e) => cambia(i, { claveRegimen: e.target.value })}>
                          {!regimenes.some((c) => c.codigo === partes[i].claveRegimen) && <option value={partes[i].claveRegimen}>{partes[i].claveRegimen}</option>}
                          {regimenes.map((c) => <option key={c.codigo} value={c.codigo}>{c.codigo} · {c.nombre}</option>)}
                        </select>
                      </td>
                      <td data-titulo="Calificación">
                        <select aria-label={`Calificación, línea ${i + 1}`} value={partes[i].calificacion} onChange={(e) => cambia(i, { calificacion: e.target.value })}>
                          {!claves.calificaciones.some((c) => c.codigo === partes[i].calificacion) && <option value={partes[i].calificacion}>{partes[i].calificacion}</option>}
                          {claves.calificaciones.map((c) => <option key={c.codigo} value={c.codigo}>{c.codigo} · {c.nombre}</option>)}
                        </select>
                      </td>
                    </tr>
                  );
                })}
              </tbody>
            </table>
          </div>
        </div>
      )}
    </Modal>
  );
}
