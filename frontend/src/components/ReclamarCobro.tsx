import { useState } from "react";
import { api } from "../lib/cliente";
import { hoyIso } from "../lib/hoy";
import { MEDIOS_RECLAMACION, type MedioReclamacion } from "../lib/ivaImpagados";
import { useToast } from "../lib/toast";
import { Campo } from "./Ficha";
import { Modal } from "./Modal";

/** De la factura que se reclama solo hace falta saber cuál es y si el cliente es un ente público. */
export interface FacturaReclamada { facturaId: string; numero: string; esAdministracion: boolean }

/** Anota que se ha reclamado el cobro de unas facturas, o el certificado del ente público que reconoce la deuda. Una misma reclamación vale para varias. */
export function ReclamarCobro({ facturas, onHecho, onCerrar }: { facturas: FacturaReclamada[]; onHecho: () => void; onCerrar: () => void }) {
  const toast = useToast();
  const entes = facturas.filter((f) => f.esAdministracion);
  const medios = MEDIOS_RECLAMACION.filter((m) => (m.valor === "Certificado") === entes.length > 0);
  const [medio, setMedio] = useState<MedioReclamacion>(medios[0].valor);
  const [fecha, setFecha] = useState(hoyIso());
  const [referencia, setReferencia] = useState("");
  const [notas, setNotas] = useState("");
  const titulo = facturas.length === 1 ? `Reclamación de la ${facturas[0].numero}` : `Reclamación de ${facturas.length} facturas`;
  if (entes.length > 0 && entes.length < facturas.length) {
    return <Modal titulo={titulo} onCerrar={onCerrar}><p>Los entes públicos no requieren reclamación, sino su certificado. Registra aparte {entes.length === 1 ? `la ${entes[0].numero}` : `las ${entes.length} de entes públicos`}.</p></Modal>;
  }

  async function guardar() {
    if (!fecha) throw new Error("Indica la fecha.");
    await api.post("/iva-impagados/reclamaciones", { facturaIds: facturas.map((f) => f.facturaId), fecha, medio, referencia: referencia.trim() || null, notas: notas.trim() || null });
    toast(facturas.length === 1 ? "Reclamación registrada." : `Reclamación registrada en ${facturas.length} facturas.`, "ok");
    onHecho();
  }
  return (
    <Modal titulo={titulo} textoGuardar="Anotar" onGuardar={guardar} onCerrar={onCerrar} ancho={600}>
      <div className="rejilla">
        <Campo etiqueta="Medio de reclamación" id="rc_medio" ancho={6}>
          <select id="rc_medio" value={medio} onChange={(e) => setMedio(e.target.value as MedioReclamacion)}>{medios.map((m) => <option key={m.valor} value={m.valor}>{m.nombre}</option>)}</select>
        </Campo>
        <Campo etiqueta="Fecha" id="rc_fecha" ancho={2} obligatorio><input id="rc_fecha" type="date" max={hoyIso()} value={fecha} onChange={(e) => setFecha(e.target.value)} /></Campo>
        <Campo etiqueta="Referencia" id="rc_referencia" ancho={4}><input id="rc_referencia" maxLength={100} value={referencia} onChange={(e) => setReferencia(e.target.value)} /></Campo>
        <Campo etiqueta="Notas" id="rc_notas" ancho={6}><textarea id="rc_notas" rows={3} maxLength={500} value={notas} onChange={(e) => setNotas(e.target.value)} /></Campo>
      </div>
    </Modal>
  );
}
