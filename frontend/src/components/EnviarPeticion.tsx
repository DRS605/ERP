import { useState } from "react";
import { api } from "../lib/cliente";
import { fecha } from "../lib/format";
import { VIAS_ENVIO, type ViaEnvio } from "../lib/pedidosCompra";
import type { Oferta, PeticionOferta } from "../lib/peticionesOferta";
import { useToast } from "../lib/toast";
import { Campo } from "./Ficha";
import { Modal } from "./Modal";

interface Envio { ofertaId: string; proveedor: string; para: string | null; problema: string | null }
interface Props {
  peticion: PeticionOferta;
  /** Ya se ha enviado por otro medio: solo se anota. */
  registrar?: boolean;
  /** El que viene marcado. Sin él, todos los que no la tienen o la tienen anterior a los cambios. */
  solo?: string;
  onHecha: (peticion: PeticionOferta) => void;
  onCerrar: () => void;
}
const porEnviar = (o: Oferta) => o.estado !== "Declinada" && (o.enviadaEn === null || o.desactualizada);
/** Sin ficha ni email no hay a dónde mandársela. */
const sinEmail = (o: Oferta) => !o.proveedorId && !o.email;

/** Manda la petición por correo a varios proveedores, a cada uno la suya, o anota que se les ha enviado. */
export function EnviarPeticion({ peticion: p, registrar = false, solo, onHecha, onCerrar }: Props) {
  const toast = useToast();
  const [elegidas, setElegidas] = useState<Set<string>>(() => new Set(p.ofertas.filter((o) => (solo ? o.id === solo : porEnviar(o) && (registrar || !sinEmail(o)))).map((o) => o.id)));
  const [via, setVia] = useState<ViaEnvio>("Email");
  const [problemas, setProblemas] = useState<Envio[]>([]);
  const ruta = `/compras/peticiones-oferta/${p.id}`;

  async function hacer() {
    if (elegidas.size === 0) throw new Error("Selecciona algún proveedor.");
    if (registrar) {
      onHecha(await api.post<PeticionOferta>(`${ruta}/marcar-enviada`, { ofertaIds: [...elegidas], via }));
      toast("Envío registrado.", "ok");
      onCerrar();
      return;
    }
    const hechos = await api.post<Envio[]>(`${ruta}/enviar`, { ofertaIds: [...elegidas] });
    onHecha(await api.get<PeticionOferta>(ruta));
    const bien = hechos.filter((e) => !e.problema);
    const mal = hechos.filter((e) => e.problema);
    if (bien.length > 0) toast(bien.length === 1 ? `Enviada a ${bien[0]?.proveedor}.` : `Enviada a ${bien.length} proveedores.`, "ok");
    if (mal.length === 0) { onCerrar(); return; }
    setProblemas(mal);
    setElegidas(new Set(mal.map((e) => e.ofertaId)));
  }

  return (
    <Modal titulo={`${registrar ? "Registrar envío de" : "Enviar"} ${p.numero}`} ancho={600} textoGuardar={registrar ? "Registrar envío" : "Enviar"} onCerrar={onCerrar} onGuardar={hacer}>
      {registrar && (
        <div className="rejilla">
          <Campo etiqueta="Vía de envío" id="ep_via" ancho={3}><select id="ep_via" value={via} onChange={(e) => setVia(e.target.value as ViaEnvio)}>{VIAS_ENVIO.map((v) => <option key={v.valor} value={v.valor}>{v.nombre}</option>)}</select></Campo>
        </div>
      )}
      <div role="group" aria-label="Proveedores">
        {p.ofertas.map((o) => {
          const problema = problemas.find((x) => x.ofertaId === o.id)?.problema;
          return (
            <label key={o.id} className="casilla">
              <input type="checkbox" disabled={!registrar && sinEmail(o)} checked={elegidas.has(o.id)}
                onChange={(e) => { const si = e.target.checked; setElegidas((antes) => { const ahora = new Set(antes); if (si) ahora.add(o.id); else ahora.delete(o.id); return ahora; }); }} />
              <span>
                {o.proveedor}
                <span className="dato-menor">{[o.email || (o.proveedorId ? "Email según ficha" : "Sin email"), o.enviadaEn && `Enviada el ${fecha(o.enviadaEn)}`, o.desactualizada && "Petición modificada"].filter(Boolean).join(" · ")}</span>
                {problema && <span className="dato-menor mal" role="alert">{problema}</span>}
              </span>
            </label>
          );
        })}
      </div>
    </Modal>
  );
}
