import { useMemo, useState } from "react";
import { api } from "../lib/cliente";
import { hoyIso } from "../lib/hoy";
import type { RecuperacionesHechas, RecuperacionPrevista } from "../lib/ivaImpagados";
import { dineroEn } from "../lib/moneda";
import { usePrevisto } from "../lib/previsto";
import { useToast } from "../lib/toast";
import { Campo } from "./Ficha";
import { Modal } from "./Modal";

interface Props {
  /** De las que se recupera el IVA. */
  facturas: { facturaId: string; numero: string }[];
  onHecho: (hechas: RecuperacionesHechas) => void;
  onCerrar: () => void;
}

/** Recupera el IVA de unas facturas sin cobrar: enseña las rectificativas que van a salir, una por cliente, y las emite. */
export function RecuperarIva({ facturas, onHecho, onCerrar }: Props) {
  const toast = useToast();
  const [fecha, setFecha] = useState(hoyIso());
  const [motivo, setMotivo] = useState("");
  const [fallos, setFallos] = useState<RecuperacionesHechas["fallos"]>([]);
  const cuerpo = useMemo(() => (fecha ? { facturaIds: facturas.map((f) => f.facturaId), fecha } : null), [facturas, fecha]);
  const { prevista, error, alDia } = usePrevisto<RecuperacionPrevista[]>("/iva-impagados/prever", cuerpo, Array.isArray);
  const numeros = new Map(facturas.map((f) => [f.facturaId, f.numero]));

  async function emitir() {
    if (!alDia) throw new Error(error || "Espera a que se calculen las rectificativas.");
    const r = await api.post<RecuperacionesHechas>("/iva-impagados", { ...cuerpo, motivo: motivo.trim() || null });
    if (r.hechas.length > 0) toast(r.hechas.length === 1 ? `Rectificativa ${r.hechas[0].numero} emitida.` : `${r.hechas.length} rectificativas emitidas.`, "ok");
    // Lo que no ha salido se queda a la vista.
    if (r.fallos.length > 0) { setFallos(r.fallos); return; }
    onHecho(r);
  }

  if (fallos.length > 0) {
    return (
      <Modal titulo="Recuperar el IVA" onCerrar={() => onHecho({ hechas: [], fallos })}>
        <div className="aviso error aviso-lista" role="alert"><p>No se ha podido recuperar el IVA de {fallos.length === 1 ? "un cliente" : `${fallos.length} clientes`}:</p><ul>{fallos.map((f) => <li key={f.clienteNombre + f.motivo}><strong>{f.clienteNombre}</strong>: {f.motivo}</li>)}</ul></div>
      </Modal>
    );
  }
  const avisos = [...new Set((prevista ?? []).flatMap((p) => p.rectificativa.avisos))];
  return (
    <Modal titulo="Recuperar el IVA" textoGuardar={prevista && prevista.length > 1 ? `Emitir ${prevista.length} rectificativas` : "Emitir la rectificativa"} onGuardar={emitir} onCerrar={onCerrar} ancho={760}>
      <div className="rejilla">
        <Campo etiqueta="Fecha" id="ri_fecha" ancho={2} obligatorio><input id="ri_fecha" type="date" max={hoyIso()} value={fecha} onChange={(e) => setFecha(e.target.value)} /></Campo>
        <Campo etiqueta="Explicación que sale en la rectificativa" id="ri_motivo" ancho={4}><input id="ri_motivo" maxLength={300} value={motivo} onChange={(e) => setMotivo(e.target.value)} /></Campo>
      </div>
      {error && <p className="aviso error" role="alert">{error}</p>}
      {!prevista ? !error && <p className="vacio-ficha">Calculando…</p> : (
        <div className="tabla-desplazable">
          <table className={`tabla-ficha${alDia ? "" : " calculando"}`} aria-label="Rectificativas que van a salir">
            <thead><tr><th>Cliente</th><th>Por</th><th>Facturas</th><th className="num">Base</th><th className="num">IVA que se recupera</th></tr></thead>
            <tbody>
              {prevista.map((p) => {
                const { dinero } = dineroEn(p.rectificativa.divisa);
                const i = p.rectificativa.importes;
                return (
                  <tr key={p.facturaIds.join()}>
                    <td data-titulo="Cliente">{p.clienteNombre}</td>
                    <td data-titulo="Por">{p.porConcurso ? "Concurso" : "Incobrable"}<span className="dato-menor">Clave {p.rectificativa.tipo}</span></td>
                    <td data-titulo="Facturas" className="mono">{p.facturaIds.map((id) => numeros.get(id)).join(", ")}</td>
                    <td data-titulo="Base" className="num">{dinero(-i.base)}</td>
                    <td data-titulo="IVA" className="num"><strong>{dinero(-(i.iva + i.recargo))}</strong></td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
      )}
      {avisos.map((a) => <p key={a} className="aviso">{a}</p>)}
      <p className="nota-campo" role="note">La venta no cambia y el cliente sigue debiendo la base. Después hay que mandarle la rectificativa y comunicársela a Hacienda antes de un mes, con el modelo 952.</p>
    </Modal>
  );
}
