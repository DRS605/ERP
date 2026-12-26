import { useMemo, useState } from "react";
import { api } from "../lib/cliente";
import { eur, eurPrecio, fecha, importe } from "../lib/format";
import { hoyIso } from "../lib/hoy";
import { DECIMALES_PRECIO, situacionDeCompra } from "../lib/pedidosCompra";
import { redondear } from "../lib/redondeo";
import { useIr } from "../lib/ruta";
import { cuerpoPedidos, eleccionDe, faltaParaPedir, gestionaCompras, pedidosQueSalen, type EleccionPedido, type LineaPorPedir, type PedidoHecho } from "../lib/solicitudesCompra";
import { useToast } from "../lib/toast";
import { cantidadCon } from "../lib/unidades";
import { DataTable, useTabla, type Columna } from "./DataTable";
import { DocumentosEnlazados, Enlace } from "./Enlace";
import { MarcaFilas, marcarFilas } from "./MarcaFilas";
import { Modal } from "./Modal";
import { ProveedorSugerido } from "./ProveedorSugerido";

interface Props {
  lineas: LineaPorPedir[];
  /** Todas marcadas al abrir. */
  todas?: boolean;
  /** Se han hecho pedidos: lo pendiente cambia. */
  onHechos: () => void;
}

/** Lo aprobado que falta por pedir: se marca, se ajusta cuánto y a quién, y salen los pedidos. */
export function SolicitadoPorPedir({ lineas, todas, onHechos }: Props) {
  const toast = useToast();
  const ir = useIr();
  const [elegidas, setElegidas] = useState<Set<string>>(() => new Set(todas ? lineas.map((l) => l.lineaId) : []));
  const [cambios, setCambios] = useState<Record<string, EleccionPedido>>({});
  const [ocupado, setOcupado] = useState(false);
  const [hechos, setHechos] = useState<PedidoHecho[] | null>(null);
  const puede = gestionaCompras();
  const hoy = hoyIso();

  const columnas = useMemo<Columna<LineaPorPedir>[]>(() => {
    const marcar = (claves: string[], marcado: boolean) => setElegidas((antes) => marcarFilas(antes, claves, marcado));
    const eleccion = (l: LineaPorPedir) => cambios[l.lineaId] ?? eleccionDe(l);
    // Lo que se ajusta es para pedirlo: queda marcado.
    const poner = (l: LineaPorPedir, cambio: Partial<EleccionPedido>) => { setCambios((c) => ({ ...c, [l.lineaId]: { ...(c[l.lineaId] ?? eleccionDe(l)), ...cambio } })); marcar([l.lineaId], true); };
    return [
      ...(puede ? [{
        clave: "marca", titulo: "", cabecera: (visibles: LineaPorPedir[]) => <MarcaFilas claves={visibles.map((l) => l.lineaId)} elegidos={elegidas} onMarcar={marcar} etiqueta="Seleccionar todas" />,
        render: (l: LineaPorPedir) => <MarcaFilas claves={[l.lineaId]} elegidos={elegidas} onMarcar={marcar} etiqueta={`Seleccionar ${l.descripcion}`} />,
      }] : []),
      {
        clave: "articulo", titulo: "Artículo", minimo: 230, valor: (l) => l.descripcion,
        render: (l) => (
          <>
            {l.productoId ? <Enlace a={`/productos/${l.productoId}`}>{l.descripcion}</Enlace> : l.descripcion}
            <span className="dato-menor"><DocumentosEnlazados documentos={[{ id: l.solicitudId, numero: l.solicitud }]} base="/solicitudes-compra" /> · {l.solicitante}</span>
            {!!l.peticionesOferta?.length && <span className="dato-menor">Ofertas: <DocumentosEnlazados documentos={l.peticionesOferta.map((o) => ({ id: o.id, numero: o.numeroCompleto }))} base="/peticiones-oferta" /></span>}
          </>
        ),
      },
      { clave: "solicitud", titulo: "Solicitud", soloExportar: true, valor: (l) => l.solicitud, render: () => null },
      { clave: "solicitante", titulo: "Solicitante", soloExportar: true, valor: (l) => l.solicitante, render: () => null },
      {
        clave: "necesaria", titulo: "Necesaria", valor: (l) => l.fechaNecesaria ?? "",
        render: (l) => <>{l.fechaNecesaria && (l.fechaNecesaria < hoy ? <span className="mal">{fecha(l.fechaNecesaria)}</span> : fecha(l.fechaNecesaria))}{l.urgente && <> <span className="pill err">Urgente</span></>}</>,
      },
      { clave: "centro", titulo: "Centro de coste", minimo: 110, filtro: "opciones", valor: (l) => l.centroCoste ?? "", render: (l) => <>{l.centroCoste}{l.almacenNombre && <span className="dato-menor">{l.almacenNombre}</span>}</> },
      { clave: "pendiente", titulo: "Pendiente", numerica: true, valor: (l) => l.pendiente, render: (l) => <>{cantidadCon(l.pendiente, l.unidad)}{l.pendiente < l.cantidad && <span className="dato-menor">De {cantidadCon(l.cantidad, l.unidad)}</span>}</> },
      ...(puede ? [{
        clave: "cantidad", titulo: "Por pedir", numerica: true, valor: (l: LineaPorPedir) => Number(eleccion(l).cantidad) || 0,
        render: (l: LineaPorPedir) => <input className="num corto" type="number" step="any" min={0} aria-label={`Cantidad por pedir de ${l.descripcion}`} value={eleccion(l).cantidad} onChange={(e) => poner(l, { cantidad: e.target.value })} />,
      }] : []),
      {
        clave: "proveedor", titulo: "Proveedor", minimo: 220, valor: (l) => eleccion(l).proveedorTexto,
        render: (l) => (puede ? <ProveedorSugerido etiqueta={`Proveedor de ${l.descripcion}`} texto={eleccion(l).proveedorTexto} onCambio={(p) => poner(l, p)} /> : l.proveedorTexto),
      },
      { clave: "precio", titulo: "Precio estimado", numerica: true, valor: (l) => l.precioEstimado ?? 0, render: (l) => (l.precioEstimado === null ? "" : eurPrecio(l.precioEstimado, DECIMALES_PRECIO)) },
    ];
  }, [elegidas, cambios, puede, hoy]);
  const tabla = useTabla(columnas, lineas);

  const pedir = lineas.filter((l) => elegidas.has(l.lineaId)).map((linea) => ({ linea, eleccion: cambios[linea.lineaId] ?? eleccionDe(linea) }));
  const salen = pedidosQueSalen(pedir);
  const total = redondear(pedir.reduce((t, { linea, eleccion }) => t + (Number(eleccion.cantidad) || 0) * (linea.precioEstimado ?? 0), 0));
  async function crear(confirmar: boolean) {
    const falta = faltaParaPedir(pedir);
    if (falta) { toast(falta, "err"); return; }
    setOcupado(true);
    try {
      setHechos(await api.post<PedidoHecho[]>("/compras/solicitudes/pedidos", cuerpoPedidos(pedir, confirmar)));
      setElegidas(new Set());
      setCambios({});
    } catch (e) {
      toast(e instanceof Error ? e.message : "No se han podido crear los pedidos.", "err");
    } finally {
      setOcupado(false);
    }
  }

  return (
    <>
      {pedir.length > 0 && (
        <div className="barra-elegidos" role="toolbar" aria-label="Con las líneas seleccionadas">
          <strong>{pedir.length} {pedir.length === 1 ? "línea" : "líneas"} · {salen} {salen === 1 ? "pedido" : "pedidos"}{total > 0 && ` · ${eur(total)}`}</strong>
          <button type="button" className="btn small" disabled={ocupado} onClick={() => void crear(false)}>{salen === 1 ? "Crear pedido" : "Crear pedidos"}</button>
          <button type="button" className="btn small secondary" disabled={ocupado} onClick={() => void crear(true)}>Crear y confirmar</button>
          {ir && <button type="button" className="btn small secondary" onClick={() => ir(`/peticiones-oferta/nuevo?lineas=${pedir.map(({ linea }) => linea.lineaId).join(",")}`)}>Pedir ofertas</button>}
          <button type="button" className="btn small ghost" onClick={() => setElegidas(new Set())}>Quitar la selección</button>
        </div>
      )}
      <div className="tarjeta-lista">
        <DataTable tabla={tabla} nombres={["línea", "líneas"]} exportarComo="solicitado-por-pedir" claveFila={(l) => l.lineaId} vacio="Sin líneas pendientes de pedir." />
      </div>
      {hechos && <PedidosHechos hechos={hechos} onCerrar={() => { setHechos(null); onHechos(); }} />}
    </>
  );
}

/** Los pedidos que se han creado y, de los que no, por qué. */
export function PedidosHechos({ hechos, onCerrar }: { hechos: PedidoHecho[]; onCerrar: () => void }) {
  const buenos = hechos.filter((h) => h.pedidoId).length;
  return (
    <Modal titulo={buenos === 1 ? "Pedido creado" : `${buenos} pedidos creados`} ancho={640} onCerrar={onCerrar} conEscape>
      <table className="tabla-ficha" aria-label="Pedidos creados">
        <thead><tr><th>Proveedor</th><th>Pedido</th><th>Situación</th><th className="num">Base imponible</th></tr></thead>
        <tbody>
          {hechos.map((h, i) => (
            <tr key={h.pedidoId ?? i}>
              <td data-titulo="Proveedor">{h.proveedor}</td>
              <td data-titulo="Pedido">{h.pedidoId ? <DocumentosEnlazados documentos={[{ id: h.pedidoId, numero: h.numero ?? "" }]} base="/pedidos-compra" /> : <span className="mal">{h.error}</span>}</td>
              <td data-titulo="Situación">{h.situacion && <span className={`pill ${situacionDeCompra({ situacion: h.situacion }).clase}`}>{situacionDeCompra({ situacion: h.situacion }).nombre}</span>}</td>
              <td data-titulo="Base imponible" className="num">{h.total !== null && importe(h.total, h.divisa ?? "EUR")}</td>
            </tr>
          ))}
        </tbody>
      </table>
    </Modal>
  );
}
