import { useState } from "react";
import { eur, tantoPorCiento } from "../lib/format";
import type { Impuesto } from "../lib/impuestos";
import type { LineaPrevista, LineaTicket } from "../lib/mostrador";
import { redondear } from "../lib/redondeo";
import { Campo } from "./Ficha";
import { Modal } from "./Modal";
import { SelectorIva } from "./SelectorIva";

interface Props {
  /** Null: un concepto nuevo, que no es un artículo. */
  linea: LineaTicket | null;
  prevista: LineaPrevista | null;
  impuestos: Impuesto[];
  general: string;
  onGuardar: (cambio: { descripcion: string; cantidad: number; precioConIva: number | null; descuento: number | null; codigoIva: string | null }) => void;
  onQuitar?: () => void;
  onCerrar: () => void;
}

const numero = (t: string) => (t.trim() && Number.isFinite(Number(t)) ? Number(t) : null);

/** Cambia una línea del ticket, o añade algo que no está en el catálogo. */
export function LineaDeTicket({ linea, prevista, impuestos, general, onGuardar, onQuitar, onCerrar }: Props) {
  const libre = !linea?.productoId;
  const [descripcion, setDescripcion] = useState(linea?.descripcion ?? "");
  const [cantidad, setCantidad] = useState(String(linea?.cantidad ?? 1));
  // Se enseña el que tiene; mientras no se toque, sigue siendo el de su tarifa.
  const [precio, setPrecio] = useState(String(linea?.precioConIva ?? prevista?.precio ?? ""));
  const [descuento, setDescuento] = useState(String(linea?.descuento ?? (prevista?.descuento || "")));
  const [aMano, setAMano] = useState({ precio: linea ? linea.precioConIva !== null : true, descuento: linea ? linea.descuento !== null : false });
  const [codigoIva, setCodigoIva] = useState(linea?.codigoIva ?? general);
  const fijo = prevista?.precioFijo === true;
  const [c, p, d] = [numero(cantidad), numero(precio), numero(descuento) ?? 0];

  function guardar() {
    if (libre && !descripcion.trim()) throw new Error("Escribe qué es.");
    if (c === null || c <= 0) throw new Error("La cantidad tiene que ser más de cero.");
    if ((libre || aMano.precio) && (p === null || p < 0)) throw new Error("Escribe su precio.");
    if (d < 0 || d > 100) throw new Error("El descuento va de 0 a 100 %.");
    onGuardar({
      descripcion: descripcion.trim(), cantidad: redondear(c, 3), precioConIva: libre || aMano.precio ? redondear(p!) : null,
      // Con el precio puesto a mano, el descuento es el que se ve: el de la tarifa ya no cuenta.
      descuento: aMano.descuento || aMano.precio ? d : null, codigoIva: libre ? codigoIva : null,
    });
  }

  return (
    <Modal conEscape titulo={linea ? linea.descripcion : "Otro concepto"} textoGuardar={linea ? "Cambiar" : "Añadir"} onCerrar={onCerrar} onGuardar={guardar}>
      <div className="rejilla">
        {libre && <Campo etiqueta="Descripción" id="lt_descripcion" ancho={6}><input id="lt_descripcion" autoFocus maxLength={300} value={descripcion} onChange={(e) => setDescripcion(e.target.value)} /></Campo>}
        <Campo etiqueta="Cantidad" id="lt_cantidad"><input id="lt_cantidad" type="number" step="any" min="0" autoFocus={!libre} value={cantidad} onChange={(e) => setCantidad(e.target.value)} /></Campo>
        <Campo etiqueta="Precio con IVA" id="lt_precio">
          <input id="lt_precio" type="number" step="0.01" min="0" disabled={fijo} value={precio} onChange={(e) => { setPrecio(e.target.value); setAMano((a) => ({ ...a, precio: true })); }} />
        </Campo>
        <Campo etiqueta="Descuento %" id="lt_descuento">
          <input id="lt_descuento" type="number" step="0.01" min="0" max="100" disabled={fijo} value={descuento} onChange={(e) => { setDescuento(e.target.value); setAMano((a) => ({ ...a, descuento: true })); }} />
        </Campo>
        {libre && <Campo etiqueta="IVA" id="lt_iva" ancho={3}><SelectorIva id="lt_iva" valor={codigoIva} opciones={impuestos} onCambio={setCodigoIva} /></Campo>}
      </div>
      {fijo && <p className="nota-campo" role="note">Su tarifa no deja cambiar el precio.</p>}
      {!libre && !fijo && (aMano.precio || aMano.descuento) && (
        <p><button type="button" className="enlace" onClick={() => onGuardar({ descripcion: linea!.descripcion, cantidad: c && c > 0 ? redondear(c, 3) : linea!.cantidad, precioConIva: null, descuento: null, codigoIva: null })}>Volver al precio de su tarifa</button></p>
      )}
      {c !== null && c > 0 && p !== null && <p className="nota-totales">Quedaría en {eur(redondear(c * redondear(p) * (1 - d / 100)))}{d > 0 && ` con el ${tantoPorCiento(d)} de descuento`}.</p>}
      {onQuitar && <p><button type="button" className="btn small terciario peligro" onClick={onQuitar}>Quitar del ticket</button></p>}
    </Modal>
  );
}
