// Hacer muchos documentos de pocos en pocos: se ve por dónde va, se puede parar y un corte no pierde lo que ya está hecho.
import { useEffect, useRef, useState } from "react";

/** Uno de los que se han pedido y cómo ha ido. */
export interface Hecho<P, R> { propuesta: P; r: R }
export interface Proceso<P, R> { total: number; hechos: Hecho<P, R>[]; termina: boolean; corte: string | null }

/** @param deCadaVez Cuántos se piden a la vez: pocos, para ver por dónde va y poder parar. */
export function useTandas<P, R>(deCadaVez: number) {
  const [proceso, setProceso] = useState<Proceso<P, R> | null>(null);
  const parado = useRef(false);
  const enMarcha = !!proceso && !proceso.termina;

  useEffect(() => {
    parado.current = false;
    // Al salir de la pantalla no se empieza ninguno más.
    return () => { parado.current = true; };
  }, []);
  // Con el trabajo a medias, el navegador pregunta antes de cerrar.
  useEffect(() => {
    if (!enMarcha) return;
    const avisar = (e: BeforeUnloadEvent) => e.preventDefault();
    window.addEventListener("beforeunload", avisar);
    return () => window.removeEventListener("beforeunload", avisar);
  }, [enMarcha]);

  /** @param enviar Hace una tanda y devuelve cómo ha ido cada uno, en el mismo orden. */
  async function empezar(pedidos: P[], enviar: (tanda: P[]) => Promise<R[]>) {
    const total = pedidos.length;
    const hechos: Hecho<P, R>[] = [];
    let corte: string | null = null;
    parado.current = false;
    setProceso({ total, hechos: [], termina: false, corte });
    for (let i = 0; i < total && !parado.current && corte === null; i += deCadaVez) {
      const tanda = pedidos.slice(i, i + deCadaVez);
      await enviar(tanda)
        .then((r) => { r.forEach((x, n) => hechos.push({ propuesta: tanda[n], r: x })); })
        .catch((e: unknown) => { corte = e instanceof Error ? e.message : "Se ha cortado la conexión."; });
      setProceso({ total, hechos: [...hechos], termina: false, corte });
    }
    setProceso({ total, hechos: [...hechos], termina: true, corte });
  }

  return { proceso, empezar, parar: () => { parado.current = true; }, olvidar: () => setProceso(null) };
}
