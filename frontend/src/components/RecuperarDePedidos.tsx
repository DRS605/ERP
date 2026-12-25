import { useState } from "react";
import { lineaDePedidoPorRecibir, quedaPorRecibir, type LineaAlbaranCompra, type LineaAlbaranForm, type PedidoPorRecibir } from "../lib/albaranesCompra";
import { cantidad, fecha } from "../lib/format";
import { hoyIso } from "../lib/hoy";
import { dineroEn, enPalabras, otraMoneda } from "../lib/moneda";
import { DECIMALES_PRECIO, textoDescuento } from "../lib/pedidosCompra";
import { cantidadCon } from "../lib/unidades";
import { MarcaFilas, marcarFilas } from "./MarcaFilas";
import { Modal } from "./Modal";

interface Props {
  pedidos: PedidoPorRecibir[];
  /** Las que ya están en el albarán, y las que tenía guardadas. */
  puestas: LineaAlbaranForm[];
  guardadas?: LineaAlbaranCompra[];
  /** La moneda del albarán, si ya tiene algo de un pedido. */
  divisa?: string;
  onRecuperar: (lineas: LineaAlbaranForm[]) => void;
  onCerrar: () => void;
}

/** Lo que el proveedor tiene por servir en sus pedidos: qué ha llegado y cuánto. */
export function RecuperarDePedidos({ pedidos, puestas, guardadas = [], divisa, onRecuperar, onCerrar }: Props) {
  const [elegidas, setElegidas] = useState<Set<string>>(new Set());
  const [escritas, setEscritas] = useState<Record<string, string>>({});
  const marcar = (claves: string[], marcado: boolean) => setElegidas((antes) => marcarFilas(antes, claves, marcado));
  const quedan = pedidos.map((p) => ({ p, lineas: p.lineas.map((l) => ({ l, queda: quedaPorRecibir(l, puestas, guardadas) })).filter((x) => x.queda > 0) })).filter((x) => x.lineas.length > 0);

  function recuperar() {
    const suyos = quedan.filter(({ lineas }) => lineas.some((x) => elegidas.has(x.l.lineaPedidoId)));
    const monedas = [...new Set(suyos.map(({ p }) => enPalabras(p.divisa)))];
    if (monedas.length > 1) throw new Error(`Los pedidos seleccionados en ${monedas.join(" y en ")} no se pueden combinar.`);
    const nuevas = suyos.flatMap(({ p, lineas }) => lineas.filter((x) => elegidas.has(x.l.lineaPedidoId)).map(({ l, queda }) => {
      const cuanto = escritas[l.lineaPedidoId] === undefined ? queda : Number(escritas[l.lineaPedidoId]);
      if (!(cuanto > 0)) throw new Error(`Indica la cantidad de «${l.descripcion}».`);
      return lineaDePedidoPorRecibir(p, l, cuanto);
    }));
    if (nuevas.length === 0) throw new Error("Selecciona las líneas recibidas.");
    onRecuperar(nuevas);
  }

  return (
    <Modal titulo="Recuperar de pedidos" ancho={900} textoGuardar="Añadir al albarán" onCerrar={onCerrar} onGuardar={quedan.length > 0 ? recuperar : undefined}>
      {quedan.length === 0 && <p className="vacio-ficha">Sin cantidades pendientes de recibir.</p>}
      {quedan.map(({ p, lineas }) => {
        const impedimento = otraMoneda(p, divisa);
        const { unitario } = dineroEn(p.divisa);
        return (
          <section key={p.id} className="documento-recuperable">
            <h3>
              {!impedimento && <MarcaFilas claves={lineas.map((x) => x.l.lineaPedidoId)} elegidos={elegidas} onMarcar={marcar} etiqueta={`Seleccionar todas las líneas del pedido ${p.numeroCompleto}`} />}
              <span>Pedido <span className="mono">{p.numeroCompleto}</span></span>
              {p.referencia && <span className="dato">Ref. proveedor {p.referencia}</span>}
              <span className="dato">{fecha(p.fecha)}</span>
              {p.fechaPrevista && <span className={p.fechaPrevista < hoyIso() ? "dato mal" : "dato"}>Entrega {fecha(p.fechaPrevista)}</span>}
              {p.almacen?.nombre && <span className="dato">{p.almacen.nombre}</span>}
            </h3>
            {impedimento && <p className="aviso" role="note">{impedimento}</p>}
            <table className="tabla-ficha tabla-lineas" aria-label={`Pendiente del ${p.numeroCompleto}`}>
              <thead><tr><th aria-label="Seleccionar" /><th>Artículo</th><th className="num">Pedido</th><th className="num">Pendiente</th><th className="num">A recibir</th><th className="num">Precio</th></tr></thead>
              <tbody>
                {lineas.map(({ l, queda }) => (
                  <tr key={l.lineaPedidoId}>
                    <td>{!impedimento && <MarcaFilas claves={[l.lineaPedidoId]} elegidos={elegidas} onMarcar={marcar} etiqueta={`Seleccionar ${l.descripcion}`} />}</td>
                    <td data-titulo="Artículo">
                      <div>
                        {l.descripcion}{l.referenciaProveedor && <span className="dato-menor">Ref. proveedor {l.referenciaProveedor}</span>}
                        {l.almacenId && l.almacenId !== p.almacen?.id && l.almacenNombre && <span className="dato-menor">{l.almacenNombre}</span>}
                      </div>
                    </td>
                    <td data-titulo="Pedido" className="num">{cantidad(l.pedida)}</td>
                    <td data-titulo="Pendiente" className="num">{cantidadCon(queda, l.unidad)}</td>
                    <td data-titulo="A recibir" className="num">
                      <input type="number" step="any" min={0} disabled={!!impedimento} className="num" aria-label={`Cantidad recibida de ${l.descripcion}`} value={escritas[l.lineaPedidoId] ?? String(queda)}
                        onChange={(e) => { setEscritas((x) => ({ ...x, [l.lineaPedidoId]: e.target.value })); marcar([l.lineaPedidoId], Number(e.target.value) > 0); }} />
                    </td>
                    <td data-titulo="Precio" className="num">{unitario(l.precioUnitario, DECIMALES_PRECIO)}{(l.descuento > 0 || l.descuento2 > 0) && <span className="dato-menor">− {textoDescuento(l.descuento, l.descuento2)} %</span>}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </section>
        );
      })}
    </Modal>
  );
}
