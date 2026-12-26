import { useEffect, useRef, useState } from "react";
import { api } from "../lib/cliente";
import { descargarListado } from "../lib/listadoTerceros";
import { useToast } from "../lib/toast";
import { Confirmacion } from "./BajaTercero";
import { Enlace } from "./Enlace";
import { OtrosDisenos } from "./OtrosDisenos";

export interface DocumentoElegido { id: string; numeroCompleto: string; /** De quién es: el cliente o, en una compra, el proveedor. */ clienteNombre: string }
interface NoEnviado extends DocumentoElegido { motivo: string }

/** De cada clase de documento, su ruta en la API y en la pantalla, y cómo se nombra. */
const CLASES = {
  presupuesto: {
    tipo: "Presupuesto", api: "/presupuestos", ficha: "/presupuestos", archivo: (n: string) => n, varios: "presupuestos", el: "el presupuesto", uno: "1 presupuesto enviado", muchos: "presupuestos enviados", juntos: "Imprimir en un PDF",
    fallo: "1 no enviado:", cada: "Cada presupuesto se envía a los emails para presupuestos de su cliente.", emails: "emails para presupuestos",
  },
  pedido: {
    tipo: "PedidoVenta", api: "/pedidos-venta", ficha: "/pedidos-venta", archivo: (n: string) => `pedido-${n}`, varios: "pedidos", el: "el pedido", uno: "1 pedido enviado", muchos: "pedidos enviados", juntos: "Imprimir en un PDF",
    fallo: "1 no enviado:", cada: "Cada pedido se envía a los emails para pedidos de su cliente.", emails: "emails para pedidos",
  },
  pedidoCompra: {
    tipo: "PedidoCompra", api: "/compras/pedidos", ficha: "/pedidos-compra", archivo: (n: string) => `pedido-${n}`, varios: "pedidos", el: "el pedido", uno: "1 pedido enviado", muchos: "pedidos enviados", juntos: "Imprimir en un PDF",
    fallo: "1 no enviado:", cada: "Cada pedido se envía a los emails para pedidos de su proveedor.", emails: "emails para pedidos",
  },
  albaranCompra: {
    tipo: "AlbaranCompra", api: "/compras/albaranes", ficha: "/albaranes-compra", archivo: (n: string) => `albaran-${n}`, varios: "albaranes", el: "el albarán", uno: "1 albarán enviado", muchos: "albaranes enviados", juntos: "Imprimir en un PDF",
    fallo: "1 no enviado:", cada: "Cada albarán se envía a los emails para albaranes de su proveedor.", emails: "emails para albaranes",
  },
  devolucionCompra: {
    tipo: "DevolucionCompra", api: "/compras/devoluciones", ficha: "/devoluciones-compra", archivo: (n: string) => `devolucion-${n}`, varios: "devoluciones", el: "la devolución", uno: "1 devolución enviada", muchos: "devoluciones enviadas", juntos: "Imprimir en un PDF",
    fallo: "1 no enviada:", cada: "Cada devolución se envía a los emails para albaranes de su proveedor.", emails: "emails para albaranes",
  },
  factura: {
    tipo: "Factura", api: "/facturas", ficha: "/facturas", archivo: (n: string) => n, varios: "facturas", el: "la factura", uno: "1 factura enviada", muchos: "facturas enviadas", juntos: "Imprimir en un PDF",
    fallo: "1 no enviada:", cada: "Cada factura se envía a los emails para facturas de su cliente.", emails: "emails para facturas",
  },
  albaran: {
    tipo: "AlbaranVenta", api: "/albaranes-venta", ficha: "/albaranes", archivo: (n: string) => `albaran-${n}`, varios: "albaranes", el: "el albarán", uno: "1 albarán enviado", muchos: "albaranes enviados", juntos: "Imprimir en un PDF",
    fallo: "1 no enviado:", cada: "Cada albarán se envía a los emails para albaranes de su cliente.", emails: "emails para albaranes",
  },
} as const;

const mensaje = (e: unknown) => (e instanceof Error ? e.message : "No se ha podido generar.");

/** Lo que se hace con varios documentos a la vez: imprimirlos en un solo PDF o mandar cada uno a su cliente o proveedor. */
/**
 * @param sinEnviar Solo se pueden imprimir.
 * @param onEnviados Después de enviarlos todos.
 * @param onIntento Después de enviarlos, aunque alguno haya fallado.
 */
export function DocumentosJuntos({ clase, documentos, sinEnviar, onEnviados, onIntento }: { clase: keyof typeof CLASES; documentos: DocumentoElegido[]; sinEnviar?: boolean; onEnviados?: () => void; onIntento?: () => void }) {
  const c = CLASES[clase];
  const toast = useToast();
  const [imprimiendo, setImprimiendo] = useState(false);
  const [preguntando, setPreguntando] = useState(false);
  const [enviando, setEnviando] = useState<number | null>(null);
  const [fallos, setFallos] = useState<NoEnviado[]>([]);
  const parar = useRef(false);
  // Al salir de la pantalla no se empieza a enviar ninguno más.
  useEffect(() => {
    parar.current = false;
    return () => { parar.current = true; };
  }, []);

  async function imprimir(diseno?: string) {
    setImprimiendo(true);
    await descargarListado(`${c.api}/impresion`, `${documentos.length === 1 ? c.archivo(documentos[0].numeroCompleto.replace(/\//g, "-")) : c.varios}.pdf`, { ids: documentos.map((d) => d.id), ...(diseno && { diseno }) })
      .catch((e: unknown) => toast(mensaje(e), "err"));
    setImprimiendo(false);
  }

  async function enviar() {
    setPreguntando(false);
    const [van, malos]: [DocumentoElegido[], NoEnviado[]] = [[...documentos], []];
    parar.current = false;
    setFallos([]);
    let hechos = 0;
    for (const d of van) {
      if (parar.current) break;
      setEnviando(hechos);
      await api.post(`${c.api}/${d.id}/enviar`, {}).catch((e: unknown) => malos.push({ ...d, motivo: mensaje(e) }));
      hechos++;
    }
    setEnviando(null);
    setFallos(malos);
    const bien = hechos - malos.length;
    const faltan = van.length - hechos;
    if (bien > 0) toast(`${bien === 1 ? c.uno : `${bien} ${c.muchos}`}${faltan > 0 ? `; ${faltan} sin enviar` : ""}.`, "ok");
    if (malos.length === 0 && faltan === 0) onEnviados?.();
    onIntento?.();
  }

  return (
    <>
      <button type="button" className="btn small secondary" disabled={imprimiendo || documentos.length === 0} onClick={() => void imprimir()}>{imprimiendo ? "Preparando el PDF…" : documentos.length > 1 ? c.juntos : "Imprimir"}</button>
      {documentos.length > 0 && <OtrosDisenos tipo={c.tipo} onElegir={(diseno) => void imprimir(diseno)} />}
      {!sinEnviar && (enviando === null
        ? <button type="button" className="btn small secondary" disabled={documentos.length === 0} onClick={() => setPreguntando(true)}>Enviar por correo</button>
        : <span role="status">Enviando {enviando + 1} de {documentos.length}… <button type="button" className="btn small terciario" onClick={() => { parar.current = true; }}>Parar</button></span>)}
      {fallos.length > 0 && (
        <div className="aviso error" role="alert">
          {fallos.length === 1 ? c.fallo : `${fallos.length} no enviados:`}
          <ul>{fallos.map((f) => <li key={f.id}><Enlace a={`${c.ficha}/${f.id}`} className="mono">{f.numeroCompleto}</Enlace> de {f.clienteNombre}: {f.motivo}</li>)}</ul>
        </div>
      )}
      {preguntando && (
        <Confirmacion titulo={`Enviar ${documentos.length === 1 ? c.el : `${documentos.length} ${c.varios}`} por correo`} textoAceptar="Enviar" onAceptar={() => void enviar()} onCancelar={() => setPreguntando(false)}>
          <p>{documentos.length === 1 ? `Se envía a los ${c.emails} de ${documentos[0].clienteNombre}.` : c.cada}</p>
        </Confirmacion>
      )}
    </>
  );
}
