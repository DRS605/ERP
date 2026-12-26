import { useState } from "react";
import { api } from "../lib/cliente";
import { cuerpoAdjuntoFactura } from "../lib/facturasCompra";
import type { DivisaConCambio } from "../lib/divisas";
import { fecha } from "../lib/format";
import { hoyIso } from "../lib/hoy";
import { dineroEn, textoMoneda, useMonedaDeVenta } from "../lib/moneda";
import { DECIMALES_PRECIO, leerDescuento, textoDescuento } from "../lib/pedidosCompra";
import { cuerpoOferta, faltaEnOferta, importeOfertado, ofertaEscrita, totalOfertado, type LineaPeticion, type Oferta, type OfertaEscrita, type PeticionOferta, type PrecioEscrito } from "../lib/peticionesOferta";
import type { FormaPago } from "../lib/formasPago";
import { cantidadCon } from "../lib/unidades";
import { Adjuntos } from "./Adjuntos";
import { conElSuyo } from "./CabeceraCompra";
import { CampoIncoterm, nombreIncoterm } from "./CabeceraVenta";
import { CampoDivisa } from "./CampoDivisa";
import { DatosDocumento } from "./DocumentoLeido";
import { Campo, SelectorMaestro } from "./Ficha";
import { Modal } from "./Modal";
import { TotalDocumento } from "./TotalDocumento";

const TIPOS_ADJUNTO = "application/pdf,image/jpeg,image/png,image/webp";
interface Props {
  peticion: PeticionOferta;
  oferta: Oferta;
  /** Los documentos se suben en el momento: la petición cambia sin cerrar. */
  onCambio: (peticion: PeticionOferta) => void;
  onCerrar: () => void;
}

function Documentos({ peticion, oferta, onCambio, puede }: Omit<Props, "onCerrar"> & { puede: boolean }) {
  const ruta = `/compras/peticiones-oferta/${peticion.id}`;
  return (
    <>
      <h3 className="seccion-ficha">Documentos adjuntos</h3>
      <Adjuntos adjuntos={oferta.adjuntos} puede={puede} tipos={TIPOS_ADJUNTO} nombre="Documentos adjuntos" textoAnadir="Adjuntar documento" vacio="Sin documentos." ruta={(id) => `${ruta}/adjuntos/${id}`}
        subir={async (x) => onCambio(await api.post<PeticionOferta>(`${ruta}/proveedores/${oferta.id}/adjuntos`, await cuerpoAdjuntoFactura(x)))}
        quitar={async (id) => onCambio(await api.del<PeticionOferta>(`${ruta}/adjuntos/${id}`))} />
    </>
  );
}

/** Lo que contesta un proveedor: el precio de cada línea y sus condiciones. */
export function RegistrarOferta({ peticion, oferta, onCambio, onCerrar, onHecha, divisas, formasPago, divisaProveedor }: Props & {
  onHecha: (peticion: PeticionOferta) => void; divisas: DivisaConCambio[]; formasPago: FormaPago[];
  /** La de su ficha: en la que se propone. */
  divisaProveedor: string;
}) {
  const [form, setForm] = useState<OfertaEscrita>(() => ofertaEscrita(peticion, oferta, hoyIso(), divisaProveedor));
  const poner = (cambio: Partial<OfertaEscrita>) => setForm((f) => ({ ...f, ...cambio }));
  const ponerPrecio = (lineaId: string, cambio: Partial<PrecioEscrito>) => setForm((f) => ({ ...f, precios: f.precios.map((x) => (x.lineaId === lineaId ? { ...x, ...cambio } : x)) }));
  const moneda = useMonedaDeVenta(form, form.fecha, oferta.fecha ? { ...oferta, fecha: oferta.fecha } : undefined);
  const { dinero } = dineroEn(form.divisa);
  const total = totalOfertado(form, peticion.lineas);
  return (
    <Modal titulo={`Oferta de ${oferta.proveedor}`} ancho={1080} textoGuardar="Guardar oferta" onCerrar={onCerrar}
      onGuardar={async () => {
        const falta = faltaEnOferta(form);
        if (falta) throw new Error(falta);
        onHecha(await api.put<PeticionOferta>(`/compras/peticiones-oferta/${peticion.id}/proveedores/${oferta.id}/oferta`, cuerpoOferta(form)));
      }}>
      <div className="rejilla">
        <Campo etiqueta="Número de oferta" id="of_ref"><input id="of_ref" maxLength={60} autoFocus value={form.referencia} onChange={(e) => poner({ referencia: e.target.value })} /></Campo>
        <Campo etiqueta="Fecha" id="of_fecha"><input id="of_fecha" type="date" max={hoyIso()} value={form.fecha} onChange={(e) => poner({ fecha: e.target.value })} /></Campo>
        <Campo etiqueta="Válida hasta" id="of_valida"><input id="of_valida" type="date" min={form.fecha} value={form.validaHasta} onChange={(e) => poner({ validaHasta: e.target.value })} /></Campo>
        <Campo etiqueta="Plazo de entrega, días" id="of_plazo"><input id="of_plazo" type="number" min={0} step={1} className="num" value={form.plazoDias} onChange={(e) => poner({ plazoDias: e.target.value })} /></Campo>
        <CampoDivisa form={form} poner={poner} maestros={{ divisas }} divisa={{ moneda, cambiar: async (divisa) => poner({ divisa, cambio: "" }) }} />
        <Campo etiqueta="Forma de pago" id="of_pago">
          <SelectorMaestro id="of_pago" valor={form.formaPagoId} opciones={conElSuyo(formasPago, oferta.formaPagoId, oferta.formaPago)} vacioTexto={oferta.proveedorId ? "Según proveedor" : "Sin asignar"} onCambio={(formaPagoId) => poner({ formaPagoId })} />
        </Campo>
        <CampoIncoterm form={form} poner={poner} />
        <Campo etiqueta="Portes" id="of_portes"><input id="of_portes" type="number" min={0} step="any" className="num" value={form.portes} onChange={(e) => poner({ portes: e.target.value })} /></Campo>
      </div>
      <h3 className="seccion-ficha">Precios</h3>
      <div className="tabla-desplazable">
        <table className="tabla-ficha tabla-lineas lineas-oferta" aria-label="Precios ofertados">
          <thead><tr><th>Artículo</th><th className="num">Cantidad</th><th className="num">Precio</th><th className="num">Descuento, %</th><th className="num">Cantidad mínima</th><th className="num">Plazo, días</th><th className="num">Importe</th></tr></thead>
          <tbody>
            {peticion.lineas.map((l) => <Precio key={l.id} linea={l} precio={form.precios.find((y) => y.lineaId === l.id)!} dinero={dinero} onCambio={(cambio) => ponerPrecio(l.id, cambio)} />)}
          </tbody>
        </table>
      </div>
      <div className="totales-documento"><TotalDocumento etiqueta="Total sin impuestos" valor={dinero(total)} fuerte /></div>
      <div className="rejilla"><Campo etiqueta="Observaciones" id="of_obs" ancho={6}><textarea id="of_obs" rows={2} maxLength={1000} value={form.observaciones} onChange={(e) => poner({ observaciones: e.target.value })} /></Campo></div>
      <Documentos peticion={peticion} oferta={oferta} onCambio={onCambio} puede />
    </Modal>
  );
}

function Precio({ linea: l, precio: x, dinero, onCambio }: { linea: LineaPeticion; precio: PrecioEscrito; dinero: (n: number) => string; onCambio: (cambio: Partial<PrecioEscrito>) => void }) {
  const [conNota, setConNota] = useState(!!x.observaciones);
  const malDescuento = x.descuento.trim() !== "" && !leerDescuento(x.descuento);
  return (
    <tr>
      <td data-titulo="Artículo">
        <div>
          {l.descripcion}{l.especificaciones && <span className="dato-menor">{l.especificaciones}</span>}
          {conNota ? <input className="nota-precio" autoFocus={!x.observaciones} aria-label={`Observaciones de ${l.descripcion}`} maxLength={200} value={x.observaciones} onChange={(e) => onCambio({ observaciones: e.target.value })} />
            : <span className="sus-referencias"><button type="button" className="enlace" aria-label={`Añadir observaciones a ${l.descripcion}`} onClick={() => setConNota(true)}>Observaciones</button></span>}
        </div>
      </td>
      <td data-titulo="Cantidad" className="num">{cantidadCon(l.cantidad, l.unidad)}</td>
      <td data-titulo="Precio" className="num"><input className="num precio" type="number" min={0} step="any" aria-label={`Precio de ${l.descripcion}`} value={x.precio} onChange={(e) => onCambio({ precio: e.target.value })} /></td>
      <td data-titulo="Descuento, %" className="num"><input className="num corto" inputMode="decimal" aria-label={`Descuento de ${l.descripcion}`} aria-invalid={malDescuento} value={x.descuento} onChange={(e) => onCambio({ descuento: e.target.value })} /></td>
      <td data-titulo="Cantidad mínima" className="num"><input className="num corto" type="number" min={0} step="any" aria-label={`Cantidad mínima de ${l.descripcion}`} value={x.cantidadMinima} onChange={(e) => onCambio({ cantidadMinima: e.target.value })} /></td>
      <td data-titulo="Plazo, días" className="num"><input className="num corto" type="number" min={0} step={1} aria-label={`Plazo de ${l.descripcion}`} value={x.plazoDias} onChange={(e) => onCambio({ plazoDias: e.target.value })} /></td>
      <td data-titulo="Importe" className="num">{x.precio.trim() === "" ? <span className="dato-menor">Sin oferta</span> : dinero(importeOfertado(x, l.cantidad))}</td>
    </tr>
  );
}

/** Una oferta que ya no se cambia: se ha comprado con ella o la petición está cerrada. */
export function ConsultarOferta({ peticion, oferta: o, onCambio, onCerrar, puede }: Props & { puede: boolean }) {
  const { dinero, unitario } = dineroEn(o.divisa);
  return (
    <Modal titulo={`Oferta de ${o.proveedor}`} ancho={960} onCerrar={onCerrar} conEscape>
      <DatosDocumento datos={[
        ["Número de oferta", o.referencia], ["Fecha", o.fecha && fecha(o.fecha)], ["Válida hasta", o.validaHasta && <span className={o.caducada ? "mal" : ""}>{fecha(o.validaHasta)}</span>], ["Plazo de entrega", o.plazoDias !== null && cantidadCon(o.plazoDias, "día")],
        ["Divisa", textoMoneda(o, "el proveedor")], ["Forma de pago", o.formaPago], ["Incoterm", nombreIncoterm(o.incoterm)], ["Observaciones", o.observaciones],
      ]} />
      <div className="tabla-desplazable">
        <table className="tabla-ficha" aria-label="Precios ofertados">
          <thead><tr><th>Artículo</th><th className="num">Cantidad</th><th className="num">Precio</th><th className="num">Descuento</th><th className="num">Importe</th></tr></thead>
          <tbody>
            {o.precios.map((x) => {
              const l = peticion.lineas.find((y) => y.id === x.lineaId)!;
              const extras = [x.cantidadMinima !== null && `Mínimo: ${cantidadCon(x.cantidadMinima, l.unidad)}`, x.plazoDias !== null && `Plazo: ${cantidadCon(x.plazoDias, "día")}`, x.observaciones].filter(Boolean).join(" · ");
              return (
                <tr key={x.lineaId}>
                  <td data-titulo="Artículo"><div>{l.descripcion}{extras && <span className="dato-menor">{extras}</span>}</div></td>
                  <td data-titulo="Cantidad" className="num">{cantidadCon(l.cantidad, l.unidad)}</td>
                  <td data-titulo="Precio" className="num">{unitario(x.precio, DECIMALES_PRECIO)}</td>
                  <td data-titulo="Descuento" className="num">{textoDescuento(x.descuento, x.descuento2) && `${textoDescuento(x.descuento, x.descuento2)} %`}</td>
                  <td data-titulo="Importe" className="num">{dinero(x.importe)}</td>
                </tr>
              );
            })}
          </tbody>
        </table>
      </div>
      <div className="totales-documento">
        {o.portes > 0 && <TotalDocumento etiqueta="Portes" valor={dinero(o.portes)} />}
        <TotalDocumento etiqueta="Total sin impuestos" valor={dinero(o.total)} fuerte />
      </div>
      <Documentos peticion={peticion} oferta={o} onCambio={onCambio} puede={puede} />
    </Modal>
  );
}
