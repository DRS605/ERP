import { useState, type ReactNode } from "react";
import { conInternacional, type AlbaranCompra, type FormularioAlbaranCompra, type InternacionalEscrito, type TransporteInternacional } from "../lib/albaranesCompra";
import { COMPRAVENTA, contenedoresConError, MODOS_TRANSPORTE, NATURALEZAS_TRANSACCION, nombreModoTransporte, nombreNaturaleza, PORTES_COMPRA } from "../lib/comercioExterior";
import { nombreDePais, PAISES } from "../lib/paises";
import type { CondicionPortes, Proveedor } from "../lib/tipos";
import { conElSuyo, laDelProveedor, type MaestrosCompra } from "./CabeceraCompra";
import { CampoCentro } from "./CabeceraVenta";
import { CampoDivisa, type ControlDivisa } from "./CampoDivisa";
import { CamposViaje } from "./DatosAlbaran";
import { Campo, SelectorMaestro } from "./Ficha";

interface Props {
  form: FormularioAlbaranCompra;
  poner: (cambio: Partial<FormularioAlbaranCompra>) => void;
  maestros: MaestrosCompra;
  /** Lo que ya tenía el guardado: se ofrece aunque ahora esté de baja. */
  guardado?: Partial<AlbaranCompra>;
}

/** De un albarán de compra: cuándo entra, con qué número lo manda el proveedor, dónde queda y cómo se paga. */
export function CamposAlbaranCompra({ form, poner, maestros, guardado = {}, formaPagoProveedor, conPedidos, fechaFija, divisa, serie }: Props & {
  formaPagoProveedor?: string | null;
  /** Viene de algún pedido: sin elegir almacén, cada línea entra en el suyo. */
  conPedidos: boolean;
  /** Ya está en alguna factura. */
  fechaFija?: boolean;
  divisa: ControlDivisa;
  serie?: ReactNode;
}) {
  const almacenes = conElSuyo(maestros.almacenes, guardado.almacenId, guardado.almacenNombre);
  return (
    <div className="rejilla">
      <Campo etiqueta="Fecha de recepción" id="ac_fecha"><input id="ac_fecha" type="date" value={form.fecha} disabled={fechaFija} onChange={(e) => poner({ fecha: e.target.value })} /></Campo>
      <Campo etiqueta="Nº de albarán del proveedor" id="ac_ref"><input id="ac_ref" maxLength={60} value={form.referencia} onChange={(e) => poner({ referencia: e.target.value })} /></Campo>
      {(almacenes.length > 1 || (!form.almacenId && almacenes.length > 0)) && (
        <Campo etiqueta="Almacén" id="ac_almacen">
          <SelectorMaestro id="ac_almacen" valor={form.almacenId} opciones={almacenes} onCambio={(almacenId) => poner({ almacenId })} vacioTexto={conPedidos ? "Según pedido" : "Sin asignar"} />
        </Campo>
      )}
      <Campo etiqueta="Forma de pago" id="ac_pago">
        <SelectorMaestro id="ac_pago" valor={form.formaPagoId} opciones={conElSuyo(maestros.formasPago, guardado.formaPagoId, guardado.formaPagoNombre)} onCambio={(formaPagoId) => poner({ formaPagoId })} vacioTexto={laDelProveedor(formaPagoProveedor)} />
      </Campo>
      <CampoDivisa form={form} poner={poner} maestros={maestros} divisa={divisa} />
      <CampoCentro form={form} poner={poner} maestros={maestros} />
      {serie}
    </div>
  );
}

/** Quién trae la mercancía, en qué condiciones, cuánto abulta y, si llega de otro país, cómo ha cruzado la frontera. */
export function CamposTransporteCompra({ form, poner, maestros, guardado = {}, proveedor }: Props & { proveedor?: Pick<Proveedor, "pais" | "regimenIva"> | null }) {
  const [abierto, setAbierto] = useState(false);
  const deFuera = (!!proveedor?.pais && proveedor.pais !== "ES") || proveedor?.regimenIva === "Intracomunitario" || proveedor?.regimenIva === "Importacion";
  return (
    <>
      <div className="rejilla">
        <Campo etiqueta="Transportista" id="ac_transp" ancho={3}>
          <SelectorMaestro id="ac_transp" valor={form.transportistaId} opciones={conElSuyo(maestros.transportistas, guardado.transportistaId, guardado.transportistaNombre)} onCambio={(transportistaId) => poner({ transportistaId })} vacioTexto="Sin transportista" />
        </Campo>
        <Campo etiqueta="Portes" id="ac_portes" ancho={3}>
          <select id="ac_portes" value={form.portes} onChange={(e) => poner({ portes: e.target.value as CondicionPortes })}>{PORTES_COMPRA.map((p) => <option key={p.valor} value={p.valor}>{p.nombre}</option>)}</select>
        </Campo>
        <CamposViaje form={form} poner={poner} maestros={maestros} />
      </div>
      {deFuera || abierto || conInternacional(form.internacional)
        ? <CamposInternacional datos={form.internacional} paisProveedor={proveedor?.pais} poner={(cambio) => poner({ internacional: { ...form.internacional, ...cambio } })} />
        : <div className="botones-lineas"><button type="button" className="btn small secondary" onClick={() => setAbierto(true)}>Añadir transporte internacional</button></div>}
    </>
  );
}

function CamposInternacional({ datos: x, paisProveedor, poner }: { datos: InternacionalEscrito; paisProveedor?: string | null; poner: (cambio: Partial<InternacionalEscrito>) => void }) {
  const texto = (campo: keyof InternacionalEscrito, etiqueta: string, largo = 80) => (
    <Campo etiqueta={etiqueta} id={`ac_i_${campo}`}><input id={`ac_i_${campo}`} maxLength={largo} value={x[campo]} onChange={(e) => poner({ [campo]: e.target.value })} /></Campo>
  );
  const malos = contenedoresConError(x.contenedor);
  return (
    <>
      <h3 className="seccion-ficha">Transporte internacional</h3>
      <div className="rejilla">
        <Campo etiqueta="Modalidad de transporte" id="ac_i_modo">
          <select id="ac_i_modo" value={x.modo} onChange={(e) => poner({ modo: e.target.value })}>
            <option value="">Sin indicar</option>
            {MODOS_TRANSPORTE.map((m) => <option key={m.codigo} value={m.codigo}>{m.codigo} · {m.nombre}</option>)}
          </select>
        </Campo>
        {texto("medio", "Buque, vuelo o tren")}
        {texto("conocimiento", "Conocimiento de embarque, AWB o CMR")}
        <Campo etiqueta="Contenedor" id="ac_i_contenedor">
          <input id="ac_i_contenedor" className="mono" maxLength={200} value={x.contenedor} onChange={(e) => poner({ contenedor: e.target.value })} aria-describedby={malos.length > 0 ? "ac_i_contenedor_nota" : undefined} />
          {malos.length > 0 && <p id="ac_i_contenedor_nota" className="nota-campo mal">Dígito de control incorrecto: {malos.join(", ")}.</p>}
        </Campo>
        {texto("precinto", "Precinto")}
        <Campo etiqueta="País de expedición" id="ac_i_pais">
          <select id="ac_i_pais" value={x.paisExpedicion} onChange={(e) => poner({ paisExpedicion: e.target.value })}>
            <option value="">{paisProveedor ? `Según proveedor (${nombreDePais(paisProveedor)})` : "Según proveedor"}</option>
            {PAISES.map((p) => <option key={p.codigo} value={p.codigo}>{p.nombre}</option>)}
          </select>
        </Campo>
        {texto("lugarCarga", "Puerto o aeropuerto de carga")}
        {texto("lugarDescarga", "Puerto o aeropuerto de descarga")}
        <Campo etiqueta="Naturaleza de la transacción" id="ac_i_naturaleza">
          <select id="ac_i_naturaleza" value={x.naturaleza || COMPRAVENTA} onChange={(e) => poner({ naturaleza: e.target.value === COMPRAVENTA ? "" : e.target.value })}>
            {NATURALEZAS_TRANSACCION.map((n) => <option key={n.codigo} value={n.codigo}>{n.codigo} · {n.nombre}</option>)}
          </select>
        </Campo>
      </div>
    </>
  );
}

/** El transporte internacional de un albarán que no se está cambiando. */
export const datosInternacionales = (x: TransporteInternacional | null | undefined): [string, ReactNode][] => (x ? [
  ["Modalidad de transporte", nombreModoTransporte(x.modo)], ["Buque, vuelo o tren", x.medio], ["Conocimiento de embarque, AWB o CMR", x.conocimiento], ["Contenedor", x.contenedor], ["Precinto", x.precinto],
  ["País de expedición", x.paisExpedicion && nombreDePais(x.paisExpedicion)], ["Puerto o aeropuerto de carga", x.lugarCarga], ["Puerto o aeropuerto de descarga", x.lugarDescarga],
  ["Naturaleza de la transacción", x.naturaleza && `${x.naturaleza} · ${nombreNaturaleza(x.naturaleza)}`],
] : []);
