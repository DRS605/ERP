import { useEffect, useMemo, useState } from "react";
import type { ContenidoAlmacen } from "../lib/almacenes";
import { api } from "../lib/cliente";
import { fecha } from "../lib/format";
import { useIr } from "../lib/ruta";
import { cantidadCon } from "../lib/unidades";
import { DataTable, type Columna } from "./DataTable";
import { EnlaceLote } from "./EnlaceLote";

/** Lo que hay en un almacén, o en una de sus ubicaciones, por artículo, sitio y lote. */
export function ContenidoDeAlmacen({ almacenId, ubicacionId }: { almacenId: string; ubicacionId?: string }) {
  const ir = useIr();
  const [lista, setLista] = useState<ContenidoAlmacen[] | null>(null);
  const [error, setError] = useState("");
  useEffect(() => {
    let vigente = true;
    api.get<ContenidoAlmacen[]>(`/inventario/almacenes/${almacenId}/contenido${ubicacionId ? `?ubicacionId=${ubicacionId}` : ""}`)
      .then((l) => vigente && setLista(Array.isArray(l) ? l : [])).catch((e: Error) => vigente && setError(e.message));
    return () => {
      vigente = false;
    };
  }, [almacenId, ubicacionId]);

  const columnas = useMemo<Columna<ContenidoAlmacen>[]>(() => {
    const filas = lista ?? [];
    return [
      { clave: "referencia", titulo: "Código", render: (c) => <span className="mono">{c.referencia}</span> },
      { clave: "articulo", titulo: "Artículo", render: (c) => <strong>{c.articulo}</strong> },
      ...(!ubicacionId && filas.some((c) => c.ubicacionId) ? [{ clave: "ubicacion", titulo: "Ubicación", render: (c: ContenidoAlmacen) => <span className="mono">{c.ubicacion}</span> }] : []),
      ...(filas.some((c) => c.lote) ? [{ clave: "lote", titulo: "Lote", valor: (c: ContenidoAlmacen) => c.lote ?? "", render: (c: ContenidoAlmacen) => <EnlaceLote codigo={c.lote} loteId={c.loteId} /> }] : []),
      ...(filas.some((c) => c.caducidad) ? [{ clave: "caducidad", titulo: "Caducidad", valor: (c: ContenidoAlmacen) => c.caducidad ?? "", render: (c: ContenidoAlmacen) => c.caducidad && fecha(c.caducidad) }] : []),
      { clave: "cantidad", titulo: "Existencias", numerica: true, valor: (c) => c.cantidad, render: (c) => <span className={c.cantidad < 0 ? "neg" : undefined}>{cantidadCon(c.cantidad, c.unidad)}</span> },
      ...(filas.some((c) => c.retenido) ? [{ clave: "retenido", titulo: "No disponible", render: (c: ContenidoAlmacen) => c.retenido && c.retenido.charAt(0).toUpperCase() + c.retenido.slice(1) }] : []),
    ];
  }, [lista, ubicacionId]);

  if (error) return <p className="aviso error" role="alert">{error}</p>;
  if (!lista) return <p className="vacio-ficha">Cargando…</p>;
  if (lista.length === 0) return <p className="vacio-ficha">{ubicacionId ? "Vacía." : "Este almacén no tiene existencias."}</p>;
  return (
    <DataTable nombres={["línea", "líneas"]} exportarComo="existencias-almacen" columnas={columnas} filas={lista} claveFila={(c) => [c.productoId, c.ubicacionId, c.lote].join("|")}
      onFila={ir && ((c) => ir(`/productos/${c.productoId}?pestana=existencias`))} />
  );
}
