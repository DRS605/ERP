import { useEffect, useRef } from "react";
import type { FormularioArticulo } from "../lib/articulos";
import { claveNombre, porNombre, useFabricantes, useMarcas } from "../lib/marcas";
import { Campo } from "./Ficha";

interface Props {
  form: FormularioArticulo;
  onForm: (cambio: (f: FormularioArticulo) => FormularioArticulo) => void;
  /** Las que ya lleva el artículo: valen aunque estén de baja. */
  guardadas?: { marca: string | null; fabricante: string | null } | null;
}

/**
 * Marca y fabricante del artículo: se escriben y se eligen de los del maestro. Uno que no está se crea al guardar. Al poner una
 * marca se propone su fabricante, si el artículo no lleva otro.
 */
export function MarcaArticulo({ form, onForm, guardadas }: Props) {
  const marcas = useMarcas();
  const fabricantes = useFabricantes();
  // El fabricante que ha puesto la marca: si se cambia de marca, cambia con ella (o se quita, si la nueva no tiene).
  const propuesto = useRef("");
  const inicial = useRef(false);
  useEffect(() => {
    if (!marcas || inicial.current) return;
    inicial.current = true;
    propuesto.current = porNombre(marcas, form.marca)?.fabricante ?? "";
  }, [marcas, form.marca]);

  function cambiarMarca(texto: string) {
    const suyo = porNombre(marcas ?? [], texto)?.fabricante ?? "";
    // Se lee ahora: React puede aplicar el cambio después de que lo propuesto ya sea lo de la marca nueva.
    const anterior = claveNombre(propuesto.current);
    propuesto.current = suyo;
    onForm((f) => {
      const cambia = !f.fabricante.trim() || claveNombre(f.fabricante) === anterior;
      return { ...f, marca: texto, fabricante: cambia ? suyo : f.fabricante };
    });
  }

  const marca = porNombre(marcas ?? [], form.marca);
  const fabricante = porNombre(fabricantes ?? [], form.fabricante);
  const notaMarca = !marcas || !form.marca.trim() || claveNombre(form.marca) === claveNombre(guardadas?.marca) ? ""
    : !marca ? "Marca nueva: se crea al guardar." : marca.activa ? "" : "Esta marca está de baja.";
  const notaFabricante = !fabricantes || !form.fabricante.trim() || claveNombre(form.fabricante) === claveNombre(guardadas?.fabricante) ? ""
    : !fabricante ? "Fabricante nuevo: se crea al guardar." : fabricante.activo ? "" : "Este fabricante está de baja.";

  return (
    <>
      <Campo etiqueta="Marca" id="ar_marca">
        <input id="ar_marca" list="ar_marcas" autoComplete="off" maxLength={80} value={form.marca} onChange={(e) => cambiarMarca(e.target.value)} />
        <datalist id="ar_marcas">{(marcas ?? []).filter((m) => m.activa).map((m) => <option key={m.id} value={m.nombre} />)}</datalist>
        {notaMarca && <p className="nota-campo" role="note">{notaMarca}</p>}
      </Campo>
      <Campo etiqueta="Fabricante" id="ar_fabricante">
        <input id="ar_fabricante" list="ar_fabricantes" autoComplete="off" maxLength={120} value={form.fabricante}
          onChange={(e) => onForm((f) => ({ ...f, fabricante: e.target.value }))} />
        <datalist id="ar_fabricantes">{(fabricantes ?? []).filter((x) => x.activo).map((x) => <option key={x.id} value={x.nombre} />)}</datalist>
        {notaFabricante && <p className="nota-campo" role="note">{notaFabricante}</p>}
      </Campo>
    </>
  );
}
