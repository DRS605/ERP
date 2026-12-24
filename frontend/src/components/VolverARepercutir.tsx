import { useMemo, useState } from "react";
import { api } from "../lib/cliente";
import type { Factura } from "../lib/facturas";
import { hoyIso } from "../lib/hoy";
import { MOTIVOS_VOLVER, type MotivoVolver, type RecuperacionIva, type RectificativaImpagoPrevista } from "../lib/ivaImpagados";
import { dineroEn, importeEn } from "../lib/moneda";
import { usePrevisto } from "../lib/previsto";
import { useToast } from "../lib/toast";
import { Campo } from "./Ficha";
import { Modal } from "./Modal";
import { leerImporte } from "./RiesgoCliente";

/** Vuelve a repercutirle al cliente el IVA que se recuperó, entero o, si es un particular, el de lo que ha pagado. */
export function VolverARepercutir({ recuperacion: r, onHecho, onCerrar }: { recuperacion: RecuperacionIva; onHecho: () => void; onCerrar: () => void }) {
  const toast = useToast();
  const { dinero } = dineroEn(r.divisa);
  const motivos = MOTIVOS_VOLVER.filter((m) => (m.valor === "ConcursoConcluido") === (r.tipo === "R2"));
  const [motivo, setMotivo] = useState<MotivoVolver>(r.cobradoDespues > 0 ? "Cobro" : motivos[0].valor);
  const [cobrado, setCobrado] = useState(r.cobradoDespues > 0 ? String(r.cobradoDespues).replace(".", ",") : "");
  const [fecha, setFecha] = useState(hoyIso());
  const [notas, setNotas] = useState("");
  const pagado = leerImporte(cobrado);
  const cuerpo = useMemo(() => (!fecha || (motivo === "Cobro" && !(pagado > 0)) ? null : { motivo, cobrado: motivo === "Cobro" ? pagado : null, fecha }), [motivo, pagado, fecha]);
  const ruta = `/iva-impagados/recuperaciones/${r.id}/volver-a-repercutir`;
  const { prevista, error, alDia } = usePrevisto<RectificativaImpagoPrevista>(`${ruta}/prever`, cuerpo, (p) => !!p?.importes);

  async function emitir() {
    if (!cuerpo) throw new Error(fecha ? "Escribe cuánto ha pagado." : "Pon la fecha.");
    if (!alDia) throw new Error(error || "Espera a que se calcule la rectificativa.");
    const f = await api.post<Factura>(ruta, { ...cuerpo, notas: notas.trim() || null });
    toast(`Rectificativa ${f.numeroCompleto} emitida.`, "ok");
    onHecho();
  }
  return (
    <Modal titulo={`Volver a repercutir el IVA de la ${r.numero}`} textoGuardar="Emitir la rectificativa" onGuardar={emitir} onCerrar={onCerrar} ancho={620}>
      <p>De {r.clienteNombre} siguen recuperados <strong>{dinero(r.quedaCuota)}</strong> de IVA, de los {dinero(r.queda)} que debía.</p>
      <div className="rejilla">
        <Campo etiqueta="Por qué" id="vr_motivo" ancho={4}>
          <select id="vr_motivo" value={motivo} onChange={(e) => setMotivo(e.target.value as MotivoVolver)}>{motivos.map((m) => <option key={m.valor} value={m.valor}>{m.nombre}</option>)}</select>
        </Campo>
        <Campo etiqueta="Fecha" id="vr_fecha" ancho={2} obligatorio><input id="vr_fecha" type="date" max={hoyIso()} value={fecha} onChange={(e) => setFecha(e.target.value)} /></Campo>
        {motivo === "Cobro" && <Campo etiqueta={`Lo que ha pagado${r.divisa === "EUR" ? "" : ` (${importeEn(r.divisa).toLowerCase()})`}`} id="vr_cobrado" ancho={2} obligatorio><input id="vr_cobrado" className="num" inputMode="decimal" value={cobrado} onChange={(e) => setCobrado(e.target.value)} /></Campo>}
        <Campo etiqueta="Explicación que sale en la rectificativa" id="vr_notas" ancho={motivo === "Cobro" ? 4 : 6}><input id="vr_notas" maxLength={300} value={notas} onChange={(e) => setNotas(e.target.value)} /></Campo>
      </div>
      {error && <p className="aviso error" role="alert">{error}</p>}
      {prevista && !error && (
        <p className={`nota-campo${alDia ? "" : " calculando"}`} role="note">
          Se le repercuten <strong>{dinero(prevista.importes.iva + prevista.importes.recargo)}</strong>, de una base de {dinero(prevista.importes.base)}, en una rectificativa con la clave {prevista.tipo}. Los debe en ella; la base la sigue debiendo en su factura.
        </p>
      )}
    </Modal>
  );
}
