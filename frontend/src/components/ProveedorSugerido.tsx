import { useId, useState } from "react";
import { useProveedoresEscritos } from "../lib/solicitudesCompra";

interface Props {
  id?: string;
  /** Nombre accesible, si no hay una etiqueta de campo que lo ponga. */
  etiqueta?: string;
  texto: string;
  onCambio: (proveedor: { proveedorId: string; proveedorTexto: string }) => void;
}

/** Un proveedor por su nombre: el de una ficha, entre los que propone al escribir, o uno que no la tiene. */
export function ProveedorSugerido({ id, etiqueta, texto, onCambio }: Props) {
  const [escribiendo, setEscribiendo] = useState(false);
  const encontrados = useProveedoresEscritos(texto, escribiendo);
  const lista = useId();
  const elegir = (escrito: string) => {
    const suyo = encontrados.find((p) => p.nombre.toLowerCase() === escrito.trim().toLowerCase());
    onCambio({ proveedorId: suyo?.id ?? "", proveedorTexto: suyo?.nombre ?? escrito });
  };
  return (
    <>
      <input id={id} aria-label={etiqueta} list={lista} maxLength={200} value={texto} autoComplete="off" onFocus={() => setEscribiendo(true)} onBlur={() => setEscribiendo(false)} onChange={(e) => elegir(e.target.value)} />
      <datalist id={lista}>{encontrados.map((p) => <option key={p.id} value={p.nombre}>{p.codigo}</option>)}</datalist>
    </>
  );
}
