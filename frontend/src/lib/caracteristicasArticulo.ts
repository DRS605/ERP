// Las características en la ficha de un artículo: las de la familia elegida en su orden, las que tiene además y las que
// distinguen a las variantes. Los valores cambiados se guardan con la ficha, desde la fecha que se diga.
import { useCallback, useEffect, useMemo, useState } from "react";
import { api } from "./cliente";
import { hoyIso } from "./cartasPorte";
import { paraEscribir, type Caracteristica, type CaracteristicaArticulo, type CaracteristicaEfectiva } from "./caracteristicas";

export interface FilaCaracteristica {
  caracteristica: Caracteristica;
  origen: CaracteristicaArticulo["origen"];
  obligatoria: boolean;
  /** Lo que tiene guardado el artículo; sin ella, aún no tiene nada. */
  guardada?: CaracteristicaArticulo;
}

interface Opciones {
  /** El artículo; sin él, un alta. */
  id?: string;
  /** Alta copiando otro artículo: toma sus valores de hoy. */
  copiaDe?: string;
  /** Las que pone la familia elegida en la ficha. */
  deFamilia?: CaracteristicaEfectiva[];
}

export function useCaracteristicasArticulo({ id, copiaDe, deFamilia }: Opciones) {
  const [maestro, setMaestro] = useState<Caracteristica[] | null>(null);
  const [guardadas, setGuardadas] = useState<CaracteristicaArticulo[] | null>(id ? null : []);
  const [anadidas, setAnadidas] = useState<string[]>([]);
  const [valores, setValores] = useState<Record<string, string>>({});
  const [desde, setDesde] = useState(hoyIso());
  const [error, setError] = useState("");

  const cargar = useCallback(() => {
    api.get<Caracteristica[]>("/caracteristicas").then((l) => setMaestro(Array.isArray(l) ? l : [])).catch((e: Error) => { setMaestro([]); setError(e.message); });
    if (!id) return;
    api.get<CaracteristicaArticulo[]>(`/productos/${id}/caracteristicas`).then((l) => setGuardadas(Array.isArray(l) ? l : [])).catch((e: Error) => setError(e.message));
  }, [id]);
  useEffect(cargar, [cargar]);
  useEffect(() => {
    if (!copiaDe) return;
    let vigente = true;
    api.get<CaracteristicaArticulo[]>(`/productos/${copiaDe}/caracteristicas`).then((l) => {
      if (!vigente || !Array.isArray(l)) return;
      const con = l.filter((c) => c.valor);
      setAnadidas(con.map((c) => c.caracteristicaId));
      setValores(Object.fromEntries(con.map((c) => [c.caracteristicaId, c.valor as string])));
    }).catch(() => undefined);
    return () => {
      vigente = false;
    };
  }, [copiaDe]);

  const filas = useMemo(() => {
    const lista: FilaCaracteristica[] = [];
    const porId = new Map((maestro ?? []).map((c) => [c.id, c]));
    const suya = new Map((guardadas ?? []).map((g) => [g.caracteristicaId, g]));
    const poner = (cid: string, origen: FilaCaracteristica["origen"], obligatoria = false) => {
      const caracteristica = porId.get(cid);
      const guardada = suya.get(cid);
      if (!caracteristica || lista.some((f) => f.caracteristica.id === cid) || (!caracteristica.activa && !guardada)) return;
      lista.push({ caracteristica, origen, obligatoria: obligatoria && caracteristica.activa, guardada });
    };
    const de = (origen: FilaCaracteristica["origen"]) => (guardadas ?? []).filter((g) => g.origen === origen).map((g) => g.caracteristicaId);
    const plantilla = de("Plantilla");
    de("Variante").forEach((c) => poner(c, "Variante"));
    (deFamilia ?? []).filter((c) => !plantilla.includes(c.caracteristicaId)).forEach((c) => poner(c.caracteristicaId, "Familia", c.obligatoria));
    (guardadas ?? []).filter((g) => (g.origen === "Familia" || g.origen === "Articulo") && (g.historico ?? []).length > 0).forEach((g) => poner(g.caracteristicaId, "Articulo"));
    anadidas.filter((c) => !plantilla.includes(c)).forEach((c) => poner(c, "Articulo"));
    plantilla.forEach((c) => poner(c, "Plantilla"));
    return lista;
  }, [maestro, guardadas, deFamilia, anadidas]);

  const editables = filas.filter((f) => f.origen === "Familia" || f.origen === "Articulo");
  const inicial = (f: FilaCaracteristica) => paraEscribir(f.caracteristica, f.guardada?.valor);
  const valor = (f: FilaCaracteristica) => paraEscribir(f.caracteristica, valores[f.caracteristica.id]) || (f.caracteristica.id in valores ? "" : inicial(f));
  const cambiadas = editables.filter((f) => valor(f).trim() !== inicial(f));

  return {
    filas,
    /** Las que se pueden añadir a este artículo. */
    disponibles: (maestro ?? []).filter((c) => c.activa && !filas.some((f) => f.caracteristica.id === c.id)),
    cargando: maestro === null || guardadas === null,
    error,
    valor,
    cambiar: (cid: string, v: string) => setValores((x) => ({ ...x, [cid]: v })),
    anadir: (cid: string) => setAnadidas((l) => [...l, cid]),
    /** Vuelve a leerlas (tras crear variantes, lo que las distingue deja de ser del artículo). */
    recargar: cargar,
    hayCambios: cambiadas.length > 0,
    desde,
    setDesde,
    /** Tras corregir el histórico: lo que devuelve la API. */
    actualizar: (lista: CaracteristicaArticulo[], cid: string) => {
      setGuardadas(lista);
      setValores(({ [cid]: _, ...resto }) => resto);
    },
    /** Lo que falta para poder guardar la ficha, o null. */
    revisar(): string | null {
      if (maestro === null || guardadas === null) return null;
      const falta = editables.find((f) => f.obligatoria && !valor(f).trim());
      if (falta) return `Falta «${falta.caracteristica.nombre}»: es obligatoria en su familia.`;
      return cambiadas.length > 0 && !desde ? "Indica desde qué día valen los cambios de las características." : null;
    },
    /** Guarda los valores cambiados en el artículo; si no hay ninguno, no hace nada. */
    async guardar(articuloId: string) {
      if (cambiadas.length === 0) return;
      const lista = await api.put<CaracteristicaArticulo[]>(`/productos/${articuloId}/caracteristicas`, {
        desde: id ? desde : null,
        valores: cambiadas.map((f) => ({ caracteristicaId: f.caracteristica.id, valor: valor(f).trim() || null })),
      });
      if (Array.isArray(lista)) setGuardadas(lista);
      setValores({});
    },
  };
}
export type EstadoCaracteristicas = ReturnType<typeof useCaracteristicasArticulo>;
