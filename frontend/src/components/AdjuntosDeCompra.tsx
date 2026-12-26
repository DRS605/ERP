import { useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { cuerpoAdjuntoFactura, TIPOS_ADJUNTO_FACTURA, type AdjuntoFactura } from "../lib/facturasCompra";
import { Adjuntos } from "./Adjuntos";
import type { Pestana } from "./Ficha";

/** Los documentos adjuntos de un pedido, un albarán o una devolución de compra. */
function AdjuntosDeCompra({ documento, puede }: { documento: string; puede: boolean }) {
  const [adjuntos, setAdjuntos] = useState<AdjuntoFactura[] | null>(null);
  const [error, setError] = useState("");
  const ruta = `/compras/${documento}/adjuntos`;
  useEffect(() => {
    let vigente = true;
    api.get<AdjuntoFactura[]>(ruta).then((suyos) => vigente && setAdjuntos(suyos)).catch((e: Error) => vigente && setError(e.message));
    return () => { vigente = false; };
  }, [ruta]);
  if (error) return <p className="aviso error" role="alert">{error}</p>;
  if (!adjuntos) return <p className="vacio-ficha">Cargando…</p>;
  return (
    <Adjuntos adjuntos={adjuntos} puede={puede} tipos={TIPOS_ADJUNTO_FACTURA} nombre="Documentos adjuntos" textoAnadir="Adjuntar documento" vacio="Sin documentos." ruta={(id) => `${ruta}/${id}`}
      subir={async (f) => setAdjuntos(await api.post<AdjuntoFactura[]>(ruta, await cuerpoAdjuntoFactura(f)))} quitar={async (id) => setAdjuntos(await api.del<AdjuntoFactura[]>(`${ruta}/${id}`))} />
  );
}

/** @param documento «pedidos/{id}», «albaranes/{id}» o «devoluciones/{id}». */
export const pestanaAdjuntos = (documento: string, puede: boolean): Pestana => ({ id: "adjuntos", titulo: "Adjuntos", contenido: <AdjuntosDeCompra documento={documento} puede={puede} /> });
