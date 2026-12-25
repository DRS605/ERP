import { useEffect, useState, type ReactNode } from "react";
import { almacenesDeEntrada, leerAlmacenes } from "../lib/almacenes";
import { useCentrosCoste } from "../lib/centrosCoste";
import { api } from "../lib/cliente";
import { PORTES_COMPRA } from "../lib/comercioExterior";
import { leerDivisas, type DivisaConCambio } from "../lib/divisas";
import type { FormaPago } from "../lib/formasPago";
import type { ControlConceptosCompra } from "../lib/conceptosCompra";
import { cargosEnOtraMoneda, conValor, usePasoADivisa } from "../lib/moneda";
import type { Almacen } from "../lib/movimientosStock";
import { conPrecioPropio, lineasCompraEnOtraMoneda, type FormularioPedidoCompra, type LineaEscrita } from "../lib/pedidosCompra";
import type { CondicionPortes, Opcion } from "../lib/tipos";
import type { Transportista } from "../lib/transportistas";
import { CampoCentro, CampoIncoterm } from "./CabeceraVenta";
import { CampoDivisa, type ControlDivisa } from "./CampoDivisa";
import { DireccionEnvio } from "./DireccionEnvio";
import { Enlace } from "./Enlace";
import { Campo, SelectorMaestro } from "./Ficha";

export type MaestrosCompra = ReturnType<typeof useMaestrosCompra>;

/** Los maestros que se eligen en la cabecera de un documento de compra. */
export function useMaestrosCompra(activo: boolean) {
  const [compradores, setCompradores] = useState<Opcion[]>([]);
  const [transportistas, setTransportistas] = useState<Transportista[]>([]);
  const [almacenes, setAlmacenes] = useState<Almacen[]>([]);
  const [formasPago, setFormasPago] = useState<FormaPago[]>([]);
  const [divisas, setDivisas] = useState<DivisaConCambio[]>([]);
  const centros = useCentrosCoste();
  useEffect(() => {
    if (!activo) return;
    api.get<Opcion[]>("/compras/pedidos/compradores").then((l) => setCompradores(Array.isArray(l) ? l : [])).catch(() => undefined);
    api.get<Transportista[]>("/transportistas").then((l) => setTransportistas(Array.isArray(l) ? l : [])).catch(() => undefined);
    api.get<FormaPago[]>("/formas-pago?uso=pagos").then((l) => setFormasPago(Array.isArray(l) ? l : [])).catch(() => undefined);
    void leerDivisas().then(setDivisas);
    void leerAlmacenes().then((l) => setAlmacenes(almacenesDeEntrada(l)));
  }, [activo]);
  return { compradores, transportistas, almacenes, centros, formasPago, divisas };
}

/** Pasa un documento de compra a otra moneda: los precios del proveedor se vuelven a pedir, y los puestos a mano se convierten. */
export function useDivisaDeCompra<L extends LineaEscrita>({ lineas, setLineas, conceptos, ...resto }: {
  lineas: L[]; setLineas: (cambio: (antes: L[]) => L[]) => void; conceptos: Pick<ControlConceptosCompra, "lista" | "cambiar">;
} & Omit<Parameters<typeof usePasoADivisa>[0], "hayImportes" | "convertir">) {
  return usePasoADivisa({
    ...resto,
    hayImportes: () => {
      const precios = lineas.some(conPrecioPropio);
      return { algunos: precios || conceptos.lista.some(conValor), avisar: precios || conceptos.lista.some((c) => conValor(c) && !c.porDefecto) };
    },
    convertir: (factor) => {
      setLineas((antes) => lineasCompraEnOtraMoneda(antes, factor));
      conceptos.cambiar((antes) => cargosEnOtraMoneda(antes, factor));
    },
  });
}

/** «Según proveedor · Giro 30 días» */
export const laDelProveedor = (nombre: string | null | undefined) => (nombre ? `Según proveedor · ${nombre}` : "Según proveedor");

/** De quién es un documento de compra. */
export function ProveedorDocumento({ proveedor, onOtro }: { proveedor: { id: string | null; nombre: string; codigo?: string | null }; onOtro?: () => void }) {
  return (
    <p className="elegido-documento">
      <span>Proveedor</span> <strong>{proveedor.id ? <Enlace a={`/proveedores/${proveedor.id}`}>{proveedor.nombre}</Enlace> : proveedor.nombre}</strong> {proveedor.codigo && <span className="mono">{proveedor.codigo}</span>}
      {onOtro && <button type="button" className="btn small ghost" onClick={onOtro}>Cambiar</button>}
    </p>
  );
}

interface Props {
  form: FormularioPedidoCompra;
  poner: (cambio: Partial<FormularioPedidoCompra>) => void;
  maestros: MaestrosCompra;
}
/** Lo que ya tenía el documento guardado: se ofrece aunque ahora esté de baja. */
interface Guardado { compradorId?: string | null; compradorNombre?: string | null; almacenId?: string | null; almacenNombre?: string | null; transportistaId?: string | null; transportistaNombre?: string | null; formaPagoId?: string | null; formaPagoNombre?: string | null }
export const conElSuyo = <T extends { id: string; nombre: string }>(lista: T[], id: string | null | undefined, nombre: string | null | undefined): Opcion[] =>
  !id || lista.some((x) => x.id === id) ? lista : [...lista, { id, nombre: nombre ?? "—" }];

/** De un pedido de compra: cuándo se hace y cuándo llega, con quién se trata, quién lo compra y cómo se paga. */
export function CamposPedidoCompra({ form, poner, maestros, guardado = {}, entregaPropuesta = "", formaPagoProveedor, personas, fechaFija, divisa, serie }: Props & {
  guardado?: Guardado;
  /** De uno nuevo, el día en que llegaría si no se dice otro. */
  entregaPropuesta?: string;
  /** Cómo se le paga si no se dice otra cosa. */
  formaPagoProveedor?: string | null;
  /** Las personas de contacto del proveedor. */
  personas: string[];
  /** Ya ha llegado algo: el día del pedido no cambia. */
  fechaFija?: boolean;
  divisa: ControlDivisa;
  /** Con qué serie se numera uno nuevo, si se puede elegir. */
  serie?: ReactNode;
}) {
  const almacenes = conElSuyo(maestros.almacenes, guardado.almacenId, guardado.almacenNombre);
  return (
    <div className="rejilla">
      <Campo etiqueta="Fecha" id="pc_fecha"><input id="pc_fecha" type="date" value={form.fecha} disabled={fechaFija} onChange={(e) => poner({ fecha: e.target.value })} /></Campo>
      <Campo etiqueta="Fecha de entrega" id="pc_entrega"><input id="pc_entrega" type="date" min={form.fecha} value={form.fechaPrevista || entregaPropuesta} onChange={(e) => poner({ fechaPrevista: e.target.value })} /></Campo>
      <Campo etiqueta="Referencia del proveedor" id="pc_ref"><input id="pc_ref" maxLength={60} value={form.referencia} onChange={(e) => poner({ referencia: e.target.value })} /></Campo>
      <Campo etiqueta="A la atención de" id="pc_atencion">
        <input id="pc_atencion" maxLength={120} list="pc_personas" value={form.atencionDe} onChange={(e) => poner({ atencionDe: e.target.value })} />
        <datalist id="pc_personas">{personas.map((p) => <option key={p} value={p} />)}</datalist>
      </Campo>
      <Campo etiqueta="Comprador" id="pc_comprador">
        <SelectorMaestro id="pc_comprador" valor={form.compradorId} opciones={conElSuyo(maestros.compradores, guardado.compradorId, guardado.compradorNombre)} onCambio={(compradorId) => poner({ compradorId })} vacioTexto="Sin comprador" />
      </Campo>
      {(almacenes.length > 1 || !!form.almacenId) && (
        <Campo etiqueta="Almacén" id="pc_almacen">
          <SelectorMaestro id="pc_almacen" valor={form.almacenId} opciones={almacenes} onCambio={(almacenId) => poner({ almacenId })} vacioTexto="Sin asignar" />
        </Campo>
      )}
      <Campo etiqueta="Forma de pago" id="pc_pago">
        <SelectorMaestro id="pc_pago" valor={form.formaPagoId} opciones={conElSuyo(maestros.formasPago, guardado.formaPagoId, guardado.formaPagoNombre)} onCambio={(formaPagoId) => poner({ formaPagoId })} vacioTexto={laDelProveedor(formaPagoProveedor)} />
      </Campo>
      <CampoDivisa form={form} poner={poner} maestros={maestros} divisa={divisa} />
      <CampoCentro form={form} poner={poner} maestros={maestros} />
      {serie}
    </div>
  );
}

/** Adónde llega, quién lo trae y quién paga los portes. */
export function CamposEntregaCompra({ form, poner, maestros, guardado = {} }: Props & { guardado?: Guardado }) {
  return (
    <div className="rejilla">
      <Campo etiqueta="Dirección de entrega" id="pc_dir" ancho={6}><DireccionEnvio id="pc_dir" valor={form.direccionEntrega} direcciones={[]} etiqueta="Dirección de entrega" vacio="Según almacén" onCambio={(direccionEntrega) => poner({ direccionEntrega })} /></Campo>
      <Campo etiqueta="Transportista" id="pc_transp" ancho={3}>
        <SelectorMaestro id="pc_transp" valor={form.transportistaId} opciones={conElSuyo(maestros.transportistas, guardado.transportistaId, guardado.transportistaNombre)} onCambio={(transportistaId) => poner({ transportistaId })} vacioTexto="Sin transportista" />
      </Campo>
      <Campo etiqueta="Portes" id="pc_portes" ancho={3}>
        <select id="pc_portes" value={form.portes} onChange={(e) => poner({ portes: e.target.value as CondicionPortes })}>{PORTES_COMPRA.map((p) => <option key={p.valor} value={p.valor}>{p.nombre}</option>)}</select>
      </Campo>
      <CampoIncoterm form={form} poner={poner} ancho={3} />
    </div>
  );
}
