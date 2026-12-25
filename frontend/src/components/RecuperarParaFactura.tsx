import { useState } from "react";
import { api } from "../lib/cliente";
import { claveConcepto, ORIGENES, paraLiquidar, repercusion, type ConceptoDeAcreedor } from "../lib/conceptosAcreedor";
import { conceptosPuestos, yaPuesto, type DocumentoPorFacturar, type LineaFacturaForm, type LineasParaFactura, type ParaFacturaCompra } from "../lib/facturasCompra";
import { cantidad, eur, fecha } from "../lib/format";
import { cuerpoMoneda, dineroEn, enPalabras, otraMoneda, type MonedaEscrita } from "../lib/moneda";
import { DECIMALES_PRECIO, textoDescuento } from "../lib/pedidosCompra";
import { redondear } from "../lib/redondeo";
import { cantidadCon } from "../lib/unidades";
import { MarcaFilas, marcarFilas } from "./MarcaFilas";
import { Modal } from "./Modal";

interface Props {
  para: Pick<ParaFacturaCompra, "proveedorId" | "albaranes" | "pedidos" | "conceptos">;
  /** Las que ya están en la factura. */
  puestas: LineaFacturaForm[];
  /** La moneda de la factura, si ya tiene algo de un documento. */
  divisa?: string;
  /** En la que está ahora: a ella se pasan los conceptos, que están en euros. */
  moneda: MonedaEscrita;
  onRecuperar: (lineas: LineasParaFactura) => void;
  onCerrar: () => void;
}

/** Los albaranes y pedidos del proveedor con algo por facturar, y los conceptos adicionales de otras compras y ventas que cobra él: qué trae la factura y cuánto de cada línea. */
export function RecuperarParaFactura({ para, puestas, divisa, moneda, onRecuperar, onCerrar }: Props) {
  const [elegidas, setElegidas] = useState<Set<string>>(new Set());
  const [escritas, setEscritas] = useState<Record<string, string>>({});
  const [agrupar, setAgrupar] = useState(false);
  const puestos = conceptosPuestos(puestas);
  const conceptos = (para.conceptos ?? []).filter((c) => !puestos.has(claveConcepto(c)));
  const marcar = (claves: string[], marcado: boolean) => setElegidas((antes) => marcarFilas(antes, claves, marcado));
  const documentos = [...para.albaranes.map((d) => ({ d, nombre: "Albarán", de: "lineaAlbaranId" as const })), ...para.pedidos.map((d) => ({ d, nombre: "Pedido", de: "lineaPedidoId" as const }))]
    .map((x) => ({ ...x, lineas: x.d.lineas.map((l) => ({ l, queda: redondear(l.pendiente - yaPuesto(l.id, puestas), 4) })).filter((y) => y.queda > 0) })).filter((x) => x.lineas.length > 0);

  async function recuperar() {
    const suyos = documentos.filter(({ lineas }) => lineas.some((x) => elegidas.has(x.l.id)));
    const monedas = [...new Set(suyos.map(({ d }) => enPalabras(d.divisa)))];
    if (monedas.length > 1) throw new Error(`Los documentos seleccionados en ${monedas.join(" y en ")} no se pueden combinar.`);
    const lineas = suyos.flatMap(({ de, lineas: todas }) => todas.filter((x) => elegidas.has(x.l.id)).map(({ l, queda }) => {
      const cuanto = escritas[l.id] === undefined ? queda : Number(escritas[l.id]);
      if (!(cuanto > 0)) throw new Error(`Indica la cantidad de «${l.descripcion}».`);
      return { [de]: l.id, cantidad: cuanto };
    }));
    const suyos2 = conceptos.filter((c) => elegidas.has(claveConcepto(c))).map(paraLiquidar);
    if (lineas.length + suyos2.length === 0) throw new Error("Selecciona las líneas facturadas.");
    onRecuperar(await api.post<LineasParaFactura>("/compras/facturas/lineas", { lineas, ...(suyos2.length > 0 && { proveedorId: para.proveedorId, conceptos: suyos2, agrupar, ...cuerpoMoneda(moneda) }) }));
  }

  return (
    <Modal titulo="Pendiente de facturar" ancho={940} textoGuardar="Añadir a la factura" onCerrar={onCerrar} onGuardar={documentos.length + conceptos.length > 0 ? recuperar : undefined}>
      {documentos.length + conceptos.length === 0 && <p className="vacio-ficha">Sin cantidades pendientes de facturar.</p>}
      {documentos.map(({ d, nombre, lineas }) => <Documento key={d.id} documento={d} nombre={nombre} lineas={lineas} impedimento={otraMoneda(d, divisa)} elegidas={elegidas} escritas={escritas} marcar={marcar} escribir={(id, texto) => setEscritas((x) => ({ ...x, [id]: texto }))} />)}
      {conceptos.length > 0 && <Conceptos conceptos={conceptos} elegidas={elegidas} marcar={marcar} agrupar={agrupar} setAgrupar={setAgrupar} />}
    </Modal>
  );
}

function Conceptos({ conceptos, elegidas, marcar, agrupar, setAgrupar }: {
  conceptos: ConceptoDeAcreedor[]; elegidas: Set<string>; marcar: (claves: string[], marcado: boolean) => void; agrupar: boolean; setAgrupar: (agrupar: boolean) => void;
}) {
  return (
    <section className="documento-recuperable">
      <h3>
        <MarcaFilas claves={conceptos.map(claveConcepto)} elegidos={elegidas} onMarcar={marcar} etiqueta="Seleccionar todos los conceptos adicionales" />
        <span>Conceptos adicionales de otros documentos</span>
        <span className="dato">{eur(redondear(conceptos.reduce((t, c) => t + c.pendiente, 0)))}</span>
        <label className="casilla dato"><input type="checkbox" checked={agrupar} onChange={(e) => setAgrupar(e.target.checked)} /> Agrupar por concepto</label>
      </h3>
      <table className="tabla-ficha tabla-lineas" aria-label="Conceptos adicionales por facturar">
        <thead><tr><th aria-label="Seleccionar" /><th>Concepto</th><th>Documento</th><th>Fecha</th><th>Cliente o proveedor</th><th className="num">Pendiente</th></tr></thead>
        <tbody>
          {conceptos.map((c) => (
            <tr key={claveConcepto(c)}>
              <td><MarcaFilas claves={[claveConcepto(c)]} elegidos={elegidas} onMarcar={marcar} etiqueta={`Seleccionar ${c.concepto} de ${c.documento}`} /></td>
              <td data-titulo="Concepto"><div>{c.concepto}<span className="dato-menor">{repercusion(c)}</span></div></td>
              <td data-titulo="Documento">{ORIGENES[c.origen].nombre}<span className="mono">{c.documento}</span></td>
              <td data-titulo="Fecha">{fecha(c.fecha)}</td>
              <td data-titulo="Cliente o proveedor">{c.tercero}</td>
              <td data-titulo="Pendiente" className="num"><div>{eur(c.pendiente)}{c.pendiente !== c.importe && <span className="dato-menor">de {eur(c.importe)}</span>}</div></td>
            </tr>
          ))}
        </tbody>
      </table>
    </section>
  );
}

function Documento({ documento: d, nombre, lineas, impedimento, elegidas, escritas, marcar, escribir }: {
  documento: DocumentoPorFacturar; nombre: string; lineas: { l: DocumentoPorFacturar["lineas"][number]; queda: number }[]; impedimento: string; elegidas: Set<string>; escritas: Record<string, string>;
  marcar: (claves: string[], marcado: boolean) => void; escribir: (id: string, texto: string) => void;
}) {
  const { unitario, dinero } = dineroEn(d.divisa);
  // Lo recibido sin precio no se factura hasta que se valora su albarán.
  const claves = lineas.filter((x) => !x.l.sinPrecio).map((x) => x.l.id);
  return (
    <section className="documento-recuperable">
      <h3>
        {!impedimento && claves.length > 0 && <MarcaFilas claves={claves} elegidos={elegidas} onMarcar={marcar} etiqueta={`Seleccionar todas las líneas del ${nombre.toLowerCase()} ${d.numeroCompleto}`} />}
        <span>{nombre} <span className="mono">{d.numeroCompleto}</span></span>
        {d.referencia && <span className="dato">Ref. proveedor {d.referencia}</span>}
        <span className="dato">{fecha(d.fecha)}</span>
        <span className="dato">{dinero(d.importe)}</span>
      </h3>
      {impedimento && <p className="aviso" role="note">{impedimento}</p>}
      <table className="tabla-ficha tabla-lineas" aria-label={`Por facturar del ${d.numeroCompleto}`}>
        <thead><tr><th aria-label="Seleccionar" /><th>Artículo</th><th className="num">Cantidad</th><th className="num">Pendiente</th><th className="num">A facturar</th><th className="num">Precio</th></tr></thead>
        <tbody>
          {lineas.map(({ l, queda }) => (
            <tr key={l.id}>
              <td>{!impedimento && !l.sinPrecio && <MarcaFilas claves={[l.id]} elegidos={elegidas} onMarcar={marcar} etiqueta={`Seleccionar ${l.descripcion}`} />}</td>
              <td data-titulo="Artículo"><div>{l.descripcion}{l.pedido && <span className="dato-menor">Pedido <span className="mono">{l.pedido}</span></span>}</div></td>
              <td data-titulo="Cantidad" className="num">{cantidad(l.cantidad)}</td>
              <td data-titulo="Pendiente" className="num">{cantidadCon(queda, l.unidad)}</td>
              <td data-titulo="A facturar" className="num">
                <input type="number" step="any" min={0} disabled={!!impedimento || l.sinPrecio} className="num" aria-label={`Cantidad facturada de ${l.descripcion}`} value={escritas[l.id] ?? String(queda)}
                  onChange={(e) => { escribir(l.id, e.target.value); marcar([l.id], Number(e.target.value) > 0); }} />
              </td>
              <td data-titulo="Precio" className="num">
                {l.sinPrecio ? <span className="mal">Sin precio</span> : <>{unitario(l.precioUnitario, DECIMALES_PRECIO)}{(l.descuento > 0 || l.descuento2 > 0) && <span className="dato-menor">− {textoDescuento(l.descuento, l.descuento2)} %</span>}</>}
              </td>
            </tr>
          ))}
        </tbody>
      </table>
    </section>
  );
}
