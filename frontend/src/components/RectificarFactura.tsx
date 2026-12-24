import { useMemo, useState } from "react";
import { api } from "../lib/cliente";
import { CAUSAS_RECTIFICACION, tiposRectificativa, type CausaRectificacion, type Factura, type TipoRectificativa } from "../lib/facturas";
import { impuestosDeVenta, nombreImpuesto, useImpuestos } from "../lib/impuestos";
import { simboloDe, useDinero, useMonedaEnUso } from "../lib/moneda";
import { cuotaPlastico, kgRepercutidos } from "../lib/plastico";
import { redondear } from "../lib/redondeo";
import { useToast } from "../lib/toast";
import { Campo } from "./Ficha";
import { Modal } from "./Modal";
import { SelectorIva } from "./SelectorIva";

interface LineaRect {
  clave: number;
  productoId: string | null;
  descripcion: string;
  cantidad: string;
  precioUnitario: string;
  descuento: string;
  codigoIva: string;
  /** Kilos de plástico por los que se le añade el impuesto en cada unidad, si la factura lo lleva aparte. */
  kgPlastico: number;
}

/** Los campos de una línea, con lo que se escribe en cada uno. */
const NUMEROS: { campo: "cantidad" | "precioUnitario" | "descuento"; id: string; titulo: string; paso: string }[] = [
  { campo: "cantidad", id: "cant", titulo: "Cant.", paso: "0.001" }, { campo: "precioUnitario", id: "prec", titulo: "Precio", paso: "any" }, { campo: "descuento", id: "dto", titulo: "Dto %", paso: "0.01" },
];

/**
 * Rectificativa por sustitución: parte de todas las líneas de la factura, con su artículo, para que el almacén se mueva solo por la diferencia. La
 * línea del impuesto de los envases de plástico no se toca: la vuelve a poner el servidor con lo que quede. Va en la moneda de la factura y con su cambio.
 */
export function RectificarFactura({ factura, onCerrar, onHecha }: { factura: Factura; onCerrar: () => void; onHecha: (rectificativa: { id: string; numeroCompleto: string } | undefined) => void }) {
  const toast = useToast();
  const { divisa, aplicado } = useMonedaEnUso();
  const { dinero } = useDinero();
  const { impuestos, general } = useImpuestos(true);
  const deVenta = useMemo(() => impuestosDeVenta(impuestos), [impuestos]);
  const tipos = tiposRectificativa(factura);
  const [causa, setCausa] = useState<CausaRectificacion | "">("");
  const [tipo, setTipo] = useState<TipoRectificativa | "">("");
  const [motivo, setMotivo] = useState("");
  const [lineas, setLineas] = useState<LineaRect[]>(() => {
    const aparte = factura.lineas.some((l) => l.esImpuestoPlastico);
    return factura.lineas.filter((l) => !l.esImpuestoPlastico).map((l, i) => ({
      clave: i, productoId: l.productoId ?? null, descripcion: l.descripcion, cantidad: String(l.cantidad), precioUnitario: String(l.precioUnitario), descuento: String(l.porcentajeDescuento || 0),
      codigoIva: l.codigoIva, kgPlastico: aparte ? kgRepercutidos(l.plastico) : 0,
    }));
  });
  const poner = (clave: number, cambio: Partial<LineaRect>) => setLineas((ls) => ls.map((l) => (l.clave === clave ? { ...l, ...cambio } : l)));

  const { total, plastico } = useMemo(() => {
    // Cada línea se redondea por su lado, como al emitirla.
    const conIva = (base: number, codigo: string) => base + redondear(base * (impuestos.find((i) => i.codigo === (codigo || general))?.porcentaje ?? 0) / 100);
    let suma = 0;
    const kgPorIva = new Map<string, number>();
    for (const l of lineas) {
      suma += conIva(redondear((Number(l.cantidad) || 0) * (Number(l.precioUnitario) || 0) * (1 - (Number(l.descuento) || 0) / 100)), l.codigoIva);
      if (l.kgPlastico) kgPorIva.set(l.codigoIva, (kgPorIva.get(l.codigoIva) ?? 0) + (Number(l.cantidad) || 0) * l.kgPlastico);
    }
    let cuota = 0;
    for (const [codigo, kg] of kgPorIva) {
      const suya = redondear(cuotaPlastico(kg) * (aplicado ?? 1));
      cuota += suya;
      suma += conIva(suya, codigo);
    }
    return { total: redondear(suma), plastico: cuota };
  }, [lineas, impuestos, general, aplicado]);

  const antes = redondear(factura.baseImponible + factura.cuotaIva);

  async function emitir() {
    if (!causa) throw new Error("Elige por qué se rectifica.");
    if (causa === "Otra" && !motivo.trim()) throw new Error("Explica por qué se rectifica.");
    const utiles = lineas.filter((l) => l.descripcion.trim() !== "" && Number(l.cantidad) > 0);
    if (utiles.length === 0) throw new Error("Deja al menos una línea con descripción y cantidad.");
    const hecha = await api.post<{ id: string; numeroCompleto: string }>(`/facturas/${factura.id}/rectificar`, {
      causa, tipo: tipo || null, motivo: motivo.trim() || null,
      lineas: utiles.map((l) => ({
        productoId: l.productoId, descripcion: l.descripcion, cantidad: Number(l.cantidad) || 0, precioUnitario: Number(l.precioUnitario) || 0, porcentajeDescuento: Number(l.descuento) || 0,
        codigoIva: l.codigoIva || general,
      })),
    });
    toast("Rectificativa emitida.", "ok");
    onHecha(hecha);
  }

  return (
    <Modal ancho={780} titulo={`Rectificar ${factura.numeroCompleto}`} onGuardar={emitir} onCerrar={onCerrar} textoGuardar="Emitir rectificativa">
      <p>La rectificativa sustituye a esta factura: contabiliza solo la diferencia y hereda sus vencimientos y sus cobros. La original queda <strong>rectificada</strong>.</p>
      <div className="rejilla">
        <Campo etiqueta="Por qué se rectifica" id="rc_causa" ancho={3}>
          <select id="rc_causa" autoFocus value={causa} onChange={(e) => { setCausa(e.target.value as CausaRectificacion | ""); setTipo(""); }}>
            <option value=""></option>
            {CAUSAS_RECTIFICACION.map((c) => <option key={c.valor} value={c.valor}>{c.nombre}</option>)}
          </select>
        </Campo>
        <Campo etiqueta="Clave para Hacienda" id="rc_tipo" ancho={3}>
          <select id="rc_tipo" disabled={!causa || tipos.length === 1} value={tipo || (causa && (tipos.length === 1 ? tipos[0].valor : CAUSAS_RECTIFICACION.find((c) => c.valor === causa)!.tipo))} onChange={(e) => setTipo(e.target.value as TipoRectificativa)}>
            {!causa && <option value=""></option>}
            {tipos.map((t) => <option key={t.valor} value={t.valor}>{t.nombre}</option>)}
          </select>
        </Campo>
        <Campo etiqueta={causa === "Otra" ? "Explicación" : "Explicación, si hace falta"} id="rc_motivo" ancho={6}><input id="rc_motivo" maxLength={300} value={motivo} onChange={(e) => setMotivo(e.target.value)} /></Campo>
      </div>
      {causa === "ErrorDatosCliente" && <p className="aviso" role="note">Sale con los datos que tiene hoy la ficha del cliente: corrígelos allí antes de emitirla.</p>}
      {lineas.map((l, i) => (
        <div key={l.clave} className="linea-rectificada">
          <div className="rejilla">
            <Campo etiqueta="Descripción" id={`rc_desc_${i}`} ancho={6}><input id={`rc_desc_${i}`} value={l.descripcion} onChange={(e) => poner(l.clave, { descripcion: e.target.value })} /></Campo>
            {NUMEROS.map((n) => (
              <Campo key={n.campo} etiqueta={n.campo === "precioUnitario" ? `${n.titulo} ${simboloDe(divisa)}` : n.titulo} id={`rc_${n.id}_${i}`} ancho={1}>
                <input id={`rc_${n.id}_${i}`} type="number" step={n.paso} value={l[n.campo]} onChange={(e) => poner(l.clave, { [n.campo]: e.target.value })} />
              </Campo>
            ))}
            <Campo etiqueta="IVA" id={`rc_iva_${i}`} ancho={2}><SelectorIva corto id={`rc_iva_${i}`} valor={l.codigoIva || general} opciones={deVenta} onCambio={(codigoIva) => poner(l.clave, { codigoIva })} /></Campo>
            <button type="button" className="btn small terciario peligro" aria-label={`Quitar la línea ${i + 1}`} disabled={lineas.length <= 1} onClick={() => setLineas((ls) => ls.filter((x) => x.clave !== l.clave))}>Quitar</button>
          </div>
        </div>
      ))}
      <p className="total-dialogo">Base + {nombreImpuesto(lineas.map((l) => l.codigoIva))} corregidos: <strong>{dinero(total)}</strong>{total !== antes && <span className="dato-menor">Antes, {dinero(antes)}</span>}</p>
      {plastico > 0 && <p className="nota-totales" role="note">Con {dinero(plastico)} del impuesto de los envases de plástico, que se calcula con lo que queda.</p>}
    </Modal>
  );
}
