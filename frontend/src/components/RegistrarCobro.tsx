import { useState } from "react";
import { api } from "../lib/cliente";
import type { PlazoPendiente } from "../lib/cobros";
import { hoyIso } from "../lib/hoy";
import { dineroEn, esEuro } from "../lib/moneda";
import { redondear } from "../lib/redondeo";
import { useToast } from "../lib/toast";
import { CampoCaja, useCajaDeCobro } from "./CampoCaja";
import { Campo } from "./Ficha";
import { useImporteEnBanco } from "./ImporteEnBanco";
import { Modal } from "./Modal";

/** Cómo se ha cobrado. */
export const METODOS_COBRO = [
  { valor: "Transferencia", nombre: "Transferencia" }, { valor: "Efectivo", nombre: "Efectivo" }, { valor: "Tarjeta", nombre: "Tarjeta" }, { valor: "Domiciliacion", nombre: "Domiciliación" },
  { valor: "Pagare", nombre: "Pagaré / cheque" },
];
/** Con qué se suele cobrar una forma de pago. */
export const metodoDeMedio = (medio?: string) => (medio === "Cheque" ? "Pagare" : METODOS_COBRO.some((m) => m.valor === medio) ? medio! : "Transferencia");

interface Props {
  factura: { id: string; numeroCompleto: string; clienteNombre: string; divisa?: string };
  /** Lo que falta por cobrar, por orden de vencimiento. */
  plazos: PlazoPendiente[];
  /** Se propone cobrar solo el vencimiento que toca. Si no, todo. */
  soloElPrimero?: boolean;
  metodo?: string;
  /** Es dinero que se le devuelve de lo que tiene a favor, que se da en negativo en `plazos`. */
  devolver?: boolean;
  onHecho: () => void;
  onCerrar: () => void;
}

/** Apunta un cobro de una factura, entero o en parte, o el dinero que se le devuelve al cliente. Si no va en euros, lo que se paga en su moneda y lo que entra o sale del banco. */
export function RegistrarCobro({ factura, plazos, soloElPrimero, metodo: suyo = "Transferencia", devolver, onHecho, onCerrar }: Props) {
  const toast = useToast();
  const euro = esEuro(factura.divisa);
  const divisa = factura.divisa ?? "";
  const { dinero } = dineroEn(factura.divisa);
  const porPagar = devolver
    ? plazos.filter((p) => p.pendiente < 0).map((p) => ({ pendiente: -p.pendiente, pendienteDivisa: p.pendienteDivisa ? -p.pendienteDivisa : p.pendienteDivisa }))
    : plazos.filter((p) => p.pendiente > 0);
  const suma = (l: PlazoPendiente[]) => redondear(l.reduce((t, p) => t + (euro ? p.pendiente : p.pendienteDivisa ?? 0), 0));
  const [importe, setImporte] = useState(String(suma(soloElPrimero ? porPagar.slice(0, 1) : porPagar)));
  const [fecha, setFecha] = useState(hoyIso());
  const [metodo, setMetodo] = useState(suyo);
  const [enCaja, setEnCaja] = useState<string | null>(null);
  const { abiertas, caja } = useCajaDeCobro(metodo, enCaja);
  const banco = useImporteEnBanco({ id: "co_banco", divisa: factura.divisa, importe, fecha, plazos: porPagar, sale: devolver });

  async function cobrar() {
const datos = { ...banco.cuerpo(), fecha: fecha || null, metodo, ...(caja && { cajaId: caja }) };
    if (devolver) await api.post(`/facturas/${factura.id}/devolver`, datos);
    else await api.post("/cobros", { facturaId: factura.id, ...datos });
    toast(devolver ? "Devolución registrada." : "Cobro registrado.", "ok");
    onHecho();
  }

  return (
    <Modal titulo={`${devolver ? "Devolver dinero de" : "Cobrar"} ${factura.numeroCompleto}`} onGuardar={cobrar} onCerrar={onCerrar} textoGuardar={devolver ? "Registrar devolución" : "Registrar cobro"}>
      <p>{factura.clienteNombre}: {devolver ? "saldo a favor" : "importe pendiente"} <strong>{dinero(suma(porPagar))}</strong>.</p>
      <div className="rejilla">
        <Campo etiqueta={euro ? "Importe (€)" : `${devolver ? "Importe devuelto" : "Importe cobrado"} (${divisa})`} id="co_importe" ancho={2}>
          <input id="co_importe" type="number" step="0.01" min="0" value={importe} onChange={(e) => setImporte(e.target.value)} />
        </Campo>
        <Campo etiqueta="Fecha" id="co_fecha" ancho={2}><input id="co_fecha" type="date" value={fecha} onChange={(e) => setFecha(e.target.value)} /></Campo>
        <Campo etiqueta="Método" id="co_metodo" ancho={2}>
          <select id="co_metodo" value={metodo} onChange={(e) => setMetodo(e.target.value)}>{METODOS_COBRO.filter((m) => !devolver || m.valor !== "Domiciliacion").map((m) => <option key={m.valor} value={m.valor}>{m.nombre}</option>)}</select>
        </Campo>
        <CampoCaja id="co_caja" etiqueta={devolver ? "Salida de caja" : "Entrada en caja"} abiertas={abiertas} caja={caja} onCambio={setEnCaja} />
        {banco.campo}
      </div>
    </Modal>
  );
}
