import { useState } from "react";
import { cantidad, fecha } from "../lib/format";
import { hoyIso } from "../lib/hoy";
import type { AgrupacionAlbaran } from "../lib/facturacionBloque";
import { avisoVariosPedidos, lineaRecuperada, quedaPorEntregar, type DocumentoRecuperable, type LineaEnAlbaran } from "../lib/lineasAlbaran";
import { dineroEn, enPalabras, otraMoneda } from "../lib/moneda";
import { Campo } from "./Ficha";
import { MarcaFilas, marcarFilas } from "./MarcaFilas";
import { Modal } from "./Modal";

/** Un albarán entrega lo que falta de los pedidos y de los presupuestos, y una factura cobra lo entregado o lo que se entrega con ella, y no más; un pedido pide lo que se presupuestó, y si el cliente quiere más, también. */
const TEXTOS = {
  albaran: {
    titulo: "Recuperar de pedidos y presupuestos", anadir: "Añadir al albarán", columna: "A entregar", tabla: "Pendiente del", nada: "Sin cantidades pendientes de entregar.", elige: "Selecciona las líneas a entregar.",
    cuanto: "Cantidad a entregar de", indica: "Indica la cantidad de", quedan: "por entregar",
  },
  pedido: {
    titulo: "Recuperar de presupuestos", anadir: "Añadir al pedido", columna: "A pedir", tabla: "Pendiente del", nada: "Sin cantidades pendientes en sus presupuestos.", elige: "Selecciona las líneas a pedir.",
    cuanto: "Cantidad a pedir de", indica: "Indica la cantidad de", quedan: "por pedir",
  },
  factura: {
    titulo: "Recuperar de albaranes, pedidos y presupuestos", anadir: "Añadir a la factura", columna: "A facturar", tabla: "Pendiente del", nada: "Sin cantidades pendientes de facturar.", elige: "Selecciona las líneas a facturar.",
    cuanto: "Cantidad a facturar de", indica: "Indica la cantidad de", quedan: "pendiente de facturar",
  },
};
/** Cómo se llama en cada documento lo que decía al principio. */
const DECIA = { "Albarán": "Entregado", Pedido: "Pedido", Presupuesto: "Presupuestado" };

interface Props {
  /** El documento al que van. */
  para?: keyof typeof TEXTOS;
  documentos: DocumentoRecuperable[];
  /** Las que ya están en él, y las que tenía guardadas. */
  puestas: LineaEnAlbaran[];
  guardadas?: LineaEnAlbaran[];
  /** Cómo quiere el cliente sus albaranes. */
  albaranes?: AgrupacionAlbaran;
  /** Uno de los clientes que lo reciben: se empieza por lo suyo. */
  recibe?: string;
  /** La moneda del documento: con lo que ya se ha recuperado en una no se junta nada en otra. */
  divisa: string;
  onRecuperar: (lineas: LineaEnAlbaran[]) => void;
  onCerrar: () => void;
}

/** Lo que el cliente tiene por servir en sus pedidos y lo que se le ha presupuestado: se elige qué se entrega o se pide y cuánto. */
export function RecuperarLineas({ para = "albaran", documentos, puestas, guardadas = [], albaranes, recibe = "", divisa, onRecuperar, onCerrar }: Props) {
  const textos = TEXTOS[para];
  const deMas = para === "pedido";
  const puesta = puestas.some((l) => l.origen) ? divisa : undefined;
  const [deQuien, setDeQuien] = useState(recibe);
  // En una factura puede haber lo de varios clientes que paga el mismo.
  const reciben = [...new Map(documentos.flatMap((d) => (para === "factura" && d.cliente ? [[d.cliente.id, d.cliente.nombre] as const] : [])))].sort((a, b) => a[1].localeCompare(b[1]));
  const suyos = deQuien && reciben.some(([id]) => id === deQuien) ? documentos.filter((d) => d.cliente?.id === deQuien) : documentos;
  const quedan = suyos.map((d) => ({ d, lineas: d.lineas.map((l) => ({ l, queda: quedaPorEntregar(l, puestas, guardadas) })).filter((x) => x.queda > 0) })).filter((x) => x.lineas.length > 0);
  const [elegidas, setElegidas] = useState<Set<string>>(new Set());
  const [escritas, setEscritas] = useState<Record<string, string>>({});
  const marcar = (claves: string[], marcado: boolean) => setElegidas((antes) => marcarFilas(antes, claves, marcado));

  const elegidos = quedan.flatMap(({ d, lineas }) => lineas.filter((x) => elegidas.has(x.l.id)).map(({ l }) => lineaRecuperada(d, l)));
  const varios = elegidos.length > 0 ? avisoVariosPedidos(albaranes, [...puestas, ...elegidos]) : null;

  function recuperar() {
    const nuevas: LineaEnAlbaran[] = [];
    const monedas = [...new Set(quedan.filter(({ lineas }) => lineas.some((x) => elegidas.has(x.l.id))).map(({ d }) => enPalabras(d.divisa)))];
    if (monedas.length > 1) throw new Error(`Los documentos seleccionados en ${monedas.join(" y en ")} no se pueden combinar.`);
    for (const { d, lineas } of quedan) {
      for (const { l, queda } of lineas.filter((x) => elegidas.has(x.l.id))) {
        const cuanto = escritas[l.id] === undefined ? queda : Number(escritas[l.id]);
        if (!(cuanto > 0)) throw new Error(`${textos.indica} «${l.descripcion}».`);
        if (cuanto > queda && !deMas) throw new Error(`«${l.descripcion}»: quedan ${cantidad(queda)} ${textos.quedan}.`);
        nuevas.push(lineaRecuperada(d, l, cuanto));
      }
    }
    if (nuevas.length === 0) throw new Error(textos.elige);
    onRecuperar(nuevas);
  }

  return (
    <Modal titulo={textos.titulo} ancho={860} textoGuardar={textos.anadir} onCerrar={onCerrar} onGuardar={quedan.length > 0 ? recuperar : undefined}>
      {reciben.length > 1 && (
        <div className="rejilla">
          <Campo etiqueta="Entregado a" id="rl_recibe" ancho={3}>
            <select id="rl_recibe" value={reciben.some(([id]) => id === deQuien) ? deQuien : ""} onChange={(e) => { setDeQuien(e.target.value); setElegidas(new Set()); }}>
              <option value="">Todos los clientes de</option>
              {reciben.map(([id, nombre]) => <option key={id} value={id}>{nombre}</option>)}
            </select>
          </Campo>
        </div>
      )}
      {quedan.length === 0 && <p className="vacio-ficha">{textos.nada}</p>}
      {quedan.map(({ d, lineas }) => {
        const impedimento = d.impedimento || otraMoneda(d, puesta);
        const { dinero, unitario } = dineroEn(d.divisa);
        const claves = impedimento ? [] : lineas.map((x) => x.l.id);
        const decia = DECIA[d.tipo];
        const caducado = d.validez !== null && d.validez < hoyIso();
        return (
          <section key={d.id} className="documento-recuperable">
            <h3>
              {!impedimento && <MarcaFilas claves={claves} elegidos={elegidas} onMarcar={marcar} etiqueta={`Seleccionar todas las líneas del ${d.tipo.toLowerCase()} ${d.numeroCompleto}`} />}
              <span>{d.tipo} <span className="mono">{d.numeroCompleto}</span></span>
              {d.facturarA && <span className="dato">{para === "factura" ? d.cliente?.nombre : `Facturar a ${d.facturarA.nombre}`}</span>}
              {d.referencia && <span className="dato">Ref. cliente {d.referencia}</span>}
              <span className="dato">{fecha(d.fecha)}</span>
              {d.fechaEntrega && <span className={d.fechaEntrega < hoyIso() ? "dato mal" : "dato"}>Para el {fecha(d.fechaEntrega)}</span>}
              {d.validez && <span className={caducado ? "dato mal" : "dato"}>{caducado ? "Caducó" : "Válido hasta"} el {fecha(d.validez)}</span>}
              <span className="dato">{dinero(d.total)}</span>
            </h3>
            {impedimento && <p className="aviso" role="note">{impedimento}</p>}
            <table className="tabla-ficha tabla-lineas" aria-label={`${textos.tabla} ${d.numeroCompleto}`}>
              <thead><tr><th aria-label="Seleccionar" /><th>Artículo</th><th className="num">{decia}</th><th className="num">Pendiente</th><th className="num">{textos.columna}</th><th className="num">Precio</th></tr></thead>
              <tbody>
                {lineas.map(({ l, queda }) => (
                  <tr key={l.id}>
                    <td>{!impedimento && <MarcaFilas claves={[l.id]} elegidos={elegidas} onMarcar={marcar} etiqueta={`Seleccionar ${l.descripcion}`} />}</td>
                    <td data-titulo="Artículo">
                      <div>
                        {l.descripcion}{l.referenciaCliente && <span className="dato-menor">Ref. cliente {l.referenciaCliente}</span>}
                        {l.pedidoNumero && <span className="dato-menor">Del pedido <span className="mono">{l.pedidoNumero}</span>{l.suReferencia && `, su ref. ${l.suReferencia}`}</span>}
                      </div>
                    </td>
                    <td data-titulo={decia} className="num">{cantidad(l.cantidad)}</td>
                    <td data-titulo="Pendiente" className="num">{cantidad(queda)}</td>
                    <td data-titulo={textos.columna} className="num">
                      <input type="number" step="any" min={0} max={deMas ? undefined : queda} disabled={!!impedimento} className="num" aria-label={`${textos.cuanto} ${l.descripcion}`} value={escritas[l.id] ?? String(queda)}
                        onChange={(e) => { setEscritas((x) => ({ ...x, [l.id]: e.target.value })); marcar([l.id], Number(e.target.value) > 0); }} />
                    </td>
                    <td data-titulo="Precio" className="num">{l.sinPrecio ? <span className="mal">Sin precio</span> : unitario(l.precioUnitario, 6)}{l.porcentajeDescuento > 0 && <span className="dato-menor">− {cantidad(l.porcentajeDescuento)} %</span>}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </section>
        );
      })}
      {varios && <p className="aviso" role="note">{varios}</p>}
    </Modal>
  );
}
