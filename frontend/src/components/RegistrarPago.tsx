import { useState } from "react";
import { api } from "../lib/cliente";
import { eur } from "../lib/format";
import { hoyIso } from "../lib/hoy";
import { useToast } from "../lib/toast";
import { CampoCaja, useCajaDeCobro } from "./CampoCaja";
import { Campo } from "./Ficha";
import { Modal } from "./Modal";
import { METODOS_COBRO } from "./RegistrarCobro";

interface Props {
  /** La factura de compra. */
  factura: { id: string; titulo: string; proveedor: string };
  /** Lo que se propone pagar, y lo que falta por pagar de lo que se está pagando. */
  importe: number;
  /** «Plazo 1 de 3, vence el 31/01/2027». */
  detalle?: string;
  metodo?: string;
  onHecho: () => void;
  onCerrar: () => void;
}

/** Apunta un pago de una factura de compra, entero o en parte. */
export function RegistrarPago({ factura, importe: propuesto, detalle, metodo: suyo = "Transferencia", onHecho, onCerrar }: Props) {
  const toast = useToast();
  const [importe, setImporte] = useState(String(propuesto));
  const [fecha, setFecha] = useState(hoyIso());
  const [metodo, setMetodo] = useState(suyo);
  const [deCaja, setDeCaja] = useState<string | null>(null);
  const { abiertas, caja } = useCajaDeCobro(metodo, deCaja);
  async function pagar() {
    await api.post("/pagos", { gastoId: factura.id, importe: Number(importe) || 0, fecha: fecha || null, metodo, ...(caja && { cajaId: caja }) });
    toast("Pago registrado.", "ok");
    onHecho();
  }
  return (
    <Modal titulo={`Pagar · ${factura.titulo}`} onGuardar={pagar} onCerrar={onCerrar} textoGuardar="Registrar pago">
      <p>{factura.proveedor}: importe pendiente <strong>{eur(propuesto)}</strong>.{detalle && ` ${detalle}.`}</p>
      <div className="rejilla">
        <Campo etiqueta="Importe (€)" id="pa_importe"><input id="pa_importe" type="number" step="0.01" min="0" value={importe} onChange={(e) => setImporte(e.target.value)} /></Campo>
        <Campo etiqueta="Fecha" id="pa_fecha"><input id="pa_fecha" type="date" value={fecha} onChange={(e) => setFecha(e.target.value)} /></Campo>
        <Campo etiqueta="Método" id="pa_metodo">
          <select id="pa_metodo" value={metodo} onChange={(e) => setMetodo(e.target.value)}>{METODOS_COBRO.map((m) => <option key={m.valor} value={m.valor}>{m.nombre}</option>)}</select>
        </Campo>
        <CampoCaja id="pa_caja" etiqueta="Salida de caja" abiertas={abiertas} caja={caja} onCambio={setDeCaja} />
      </div>
    </Modal>
  );
}
