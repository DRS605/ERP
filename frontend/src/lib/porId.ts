import { useEffect, useState } from "react";
import { api } from "./cliente";

/** Lee un registro por cada id, una sola vez. Mientras llega no está; null si no se ha podido leer. */
export function usePorId<T>(ids: string[], ruta: (id: string) => string): ReadonlyMap<string, T | null> {
  const [leidos, setLeidos] = useState<ReadonlyMap<string, T | null>>(new Map());
  const faltan = [...new Set(ids)].filter((id) => id && !leidos.has(id)).join(",");
  useEffect(() => {
    if (!faltan) return;
    let vigente = true;
    void Promise.all(faltan.split(",").map((id) => api.get<T>(ruta(id)).then((r) => [id, r ?? null] as const).catch(() => [id, null] as const)))
      .then((todos) => vigente && setLeidos((antes) => new Map([...antes, ...todos])));
    return () => {
      vigente = false;
    };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [faltan]);
  return leidos;
}
