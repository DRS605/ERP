import { useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { conSuSigno, eurosQueSalda, type PlazoPendiente } from "../lib/cobros";
import { eur, fecha as dia } from "../lib/format";
import { hoyIso } from "../lib/hoy";
import { dineroEn, esEuro, leerCambio, textoCambio, type CambioDelDia } from "../lib/moneda";
import { redondear } from "../lib/redondeo";
import { useToast } from "../lib/toast";
import { CampoCaja, useCajaDeCobro } from "./CampoCaja";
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
  // Los euros que entran se proponen al cambio de ese día, hasta que se escriban.
  const [enBanco, setEnBanco] = useState<string | null>(null);
  const [cambio, setCambio] = useState<CambioDelDia | null | undefined>();
  useEffect(() => {
    if (euro) return;
    let vigente = true;
    setCambio(undefined);
    void leerCambio(divisa, fecha).then((c) => vigente && setCambio(c));
    return () => { vigente = false; };
  }, [euro, divisa, fecha]);
  const euros = enBanco ?? (cambio && Number(importe) > 0 ? String(redondear(Number(importe) / cambio.porEuro)) : "");
  const salda = euro ? 0 : eurosQueSalda(porPagar, Number(importe) || 0);
  // Al devolver, lo que sale de más es lo que se pierde.
  const diferencia = redondear(devolver ? salda - Number(euros) : Number(euros) - salda);

  async function cobrar() {
    if (!euro && !(Number(euros) > 0)) throw new Error(`Indica el importe en euros ${devolver ? "salido del" : "entrado en el"} banco.`);
    const datos = { importe: Number(euro ? importe : euros) || 0, ...(!euro && { importeDivisa: Number(importe) || 0 }), fecha: fecha || null, metodo, ...(caja && { cajaId: caja }) };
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
        {!euro && (
          <>
            <Campo etiqueta={devolver ? "Salida de banco (€)" : "Entrada en banco (€)"} id="co_banco" ancho={2}>
              <input id="co_banco" type="number" step="0.01" min="0" value={euros} onChange={(e) => setEnBanco(e.target.value)} />
            </Campo>
            <div className="campo ancho-4 nota-cobro">
              {enBanco === null && cambio && <p>A {textoCambio(cambio.porEuro, divisa)}{cambio.fecha === fecha ? "" : `, del ${dia(cambio.fecha)}`}. Si el banco ha {devolver ? "cargado" : "abonado"} otra cantidad, cámbiala.</p>}
              {enBanco === null && cambio === null && <p>Sin tipo de cambio de {divisa} para esa fecha: indica el importe en euros {devolver ? "pagado" : "ingresado"}.</p>}
              {Number(euros) > 0 && salda > 0 && (
                <p>Salda {eur(salda)} de la factura.{diferencia !== 0 && <> Diferencia de cambio: <strong className={diferencia < 0 ? "mal" : undefined}>{conSuSigno(diferencia)}</strong>.</>}</p>
              )}
            </div>
          </>
        )}
      </div>
    </Modal>
  );
}
