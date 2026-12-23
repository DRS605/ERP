import { useState } from "react";
import { api } from "../lib/cliente";
import { eur } from "../lib/format";
import { hoyIso } from "../lib/hoy";
import { useToast } from "../lib/toast";
import { Campo } from "./Ficha";
import { Modal } from "./Modal";

/** Cómo se ha cobrado. */
export const METODOS_COBRO = [
  { valor: "Transferencia", nombre: "Transferencia" }, { valor: "Efectivo", nombre: "Efectivo" }, { valor: "Tarjeta", nombre: "Tarjeta" }, { valor: "Domiciliacion", nombre: "Domiciliación" },
  { valor: "Pagare", nombre: "Pagaré / cheque" },
];
/** Con qué se suele cobrar una forma de pago. */
export const metodoDeMedio = (medio?: string) => (medio === "Cheque" ? "Pagare" : METODOS_COBRO.some((m) => m.valor === medio) ? medio! : "Transferencia");

interface Props {
  factura: { id: string; numeroCompleto: string; clienteNombre: string };
  pendiente: number;
  /** Lo que se propone cobrar, si no es todo: el vencimiento que toca. */
  propuesto?: number;
  metodo?: string;
  onHecho: () => void;
  onCerrar: () => void;
}

/** Apunta un cobro de una factura, entero o en parte. */
export function RegistrarCobro({ factura, pendiente, propuesto = pendiente, metodo: suyo = "Transferencia", onHecho, onCerrar }: Props) {
  const toast = useToast();
  const [importe, setImporte] = useState(String(propuesto));
  const [fecha, setFecha] = useState(hoyIso());
  const [metodo, setMetodo] = useState(suyo);

  async function cobrar() {
    await api.post("/cobros", { facturaId: factura.id, importe: Number(importe) || 0, fecha: fecha || null, metodo });
    toast("Cobro registrado.", "ok");
    onHecho();
  }

  return (
    <Modal titulo={`Cobrar ${factura.numeroCompleto}`} onGuardar={cobrar} onCerrar={onCerrar} textoGuardar="Registrar cobro">
      <p>{factura.clienteNombre} tiene por pagar <strong>{eur(pendiente)}</strong>.</p>
      <div className="rejilla">
        <Campo etiqueta="Importe (€)" id="co_importe" ancho={2}><input id="co_importe" type="number" step="0.01" min="0" value={importe} onChange={(e) => setImporte(e.target.value)} /></Campo>
        <Campo etiqueta="Fecha" id="co_fecha" ancho={2}><input id="co_fecha" type="date" value={fecha} onChange={(e) => setFecha(e.target.value)} /></Campo>
        <Campo etiqueta="Método" id="co_metodo" ancho={2}>
          <select id="co_metodo" value={metodo} onChange={(e) => setMetodo(e.target.value)}>{METODOS_COBRO.map((m) => <option key={m.valor} value={m.valor}>{m.nombre}</option>)}</select>
        </Campo>
      </div>
    </Modal>
  );
}
