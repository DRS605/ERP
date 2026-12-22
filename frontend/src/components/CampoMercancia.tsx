import { useEffect, useId, useRef, useState, type ReactNode } from "react";
import type { FormularioArticulo } from "../lib/articulos";
import { cantidad, fecha } from "../lib/format";
import { numeroDeTexto } from "../lib/tabla";
import { buscarMercancias, codigoConEspacios, esCodigo, limpiarCodigo, useMercancia, type CodigoMercancia, type MercanciaDeArticulo } from "../lib/mercancias";
import { DescripcionMercancia } from "./DescripcionMercancia";
import { Campo } from "./Ficha";

interface Props {
  id: string;
  /** Sin espacios si es un código; lo que haya escrito si no. */
  valor: string;
  onCambio: (codigo: string) => void;
  children?: ReactNode;
}

/** Código de mercancía: se escribe, o se busca por sus primeras cifras o por palabras de su descripción. */
export function CampoMercancia({ id, valor, onCambio, children }: Props) {
  const [enFoco, setEnFoco] = useState(false);
  const [encontrados, setEncontrados] = useState<CodigoMercancia[]>([]);
  const [marcado, setMarcado] = useState(-1);
  const lista = useId();
  const pedido = useRef(0);
  const limpio = limpiarCodigo(valor);

  function escribir(texto: string) {
    const codigo = limpiarCodigo(texto);
    onCambio(esCodigo(codigo) ? codigo : texto);
    const n = ++pedido.current;
    const q = texto.trim();
    if (q.length < 2) {
      setEncontrados([]);
      return;
    }
    setTimeout(() => {
      if (n !== pedido.current) return;
      buscarMercancias(q).then((l) => {
        if (n !== pedido.current) return;
        // Si ya está entero no hay nada que elegir.
        setEncontrados(l.length === 1 && l[0].codigo === codigo ? [] : l);
        setMarcado(-1);
      }).catch(() => n === pedido.current && setEncontrados([]));
    }, 200);
  }

  function elegir(c: CodigoMercancia) {
    pedido.current++;
    setEncontrados([]);
    onCambio(c.codigo);
  }

  const abierta = enFoco && encontrados.length > 0;
  return (
    <Campo etiqueta="Código de mercancía (NC)" id={id}>
      <div className="buscador-articulo">
        <input id={id} className="mono" role="combobox" aria-expanded={abierta} aria-controls={lista} aria-autocomplete="list" aria-activedescendant={abierta && marcado >= 0 ? `${lista}-${marcado}` : undefined}
          autoComplete="off" maxLength={80} value={codigoConEspacios(valor)} onChange={(e) => escribir(e.target.value)} onFocus={() => setEnFoco(true)} onBlur={() => setEnFoco(false)}
          onKeyDown={(e) => {
            if (!abierta) return;
            if (e.key === "ArrowDown" || e.key === "ArrowUp") {
              e.preventDefault();
              setMarcado((m) => Math.min(encontrados.length - 1, Math.max(0, m + (e.key === "ArrowDown" ? 1 : -1))));
            } else if (e.key === "Enter" && encontrados[marcado]) {
              e.preventDefault();
              elegir(encontrados[marcado]);
            } else if (e.key === "Escape") {
              e.stopPropagation();
              setEncontrados([]);
            }
          }} />
        {abierta && (
          <ul id={lista} role="listbox" aria-label="Códigos encontrados" className="lista-mercancias">
            {encontrados.map((c, i) => (
              <li key={c.id} id={`${lista}-${i}`} role="option" aria-selected={i === marcado} onMouseEnter={() => setMarcado(i)} onMouseDown={(e) => { e.preventDefault(); elegir(c); }}>
                <span className="mono">{codigoConEspacios(c.codigo)}</span>{c.caducado && <span className="pill err marca-baja">Caducado</span>}
                <DescripcionMercancia texto={c.descripcion} />
              </li>
            ))}
          </ul>
        )}
      </div>
      {limpio !== "" && !esCodigo(limpio) && !enFoco && <p className="nota-campo" role="note">Tiene 8 cifras (nomenclatura combinada) o 10 (TARIC).</p>}
      {children}
    </Campo>
  );
}

/** Qué es el código: su descripción, y si es nuevo o ya no vale. */
export function NotaMercancia({ mercancia }: { mercancia: MercanciaDeArticulo | null }) {
  if (!mercancia) return null;
  return (
    <div className="nota-campo nota-fila nota-mercancia" role="note">
      {mercancia.caducado && <span className="mal">Este código dejó de valer el {fecha(mercancia.vigenteHasta)}. </span>}
      {!mercancia.enMaestro && <span>Código nuevo: se da de alta al guardar. </span>}
      {mercancia.descripcion && <span title={mercancia.descripcion}>{mercancia.descripcion}</span>}
    </div>
  );
}

interface PropsArticulo {
  form: FormularioArticulo;
  onForm: (cambio: (f: FormularioArticulo) => FormularioArticulo) => void;
}

/**
 * Código de mercancía de un artículo y, si se declara en otra unidad además de los kilos, cuántas lleva cada unidad del artículo: se
 * calculan cuando salen de su unidad o de su peso y, si no, se escriben.
 */
export function MercanciaArticulo({ form, onForm }: PropsArticulo) {
  const mercancia = useMercancia(form.codigoIntrastat, form.unidad, numeroDeTexto(form.pesoNeto));
  // Lo escrito es de la unidad del código que había: si se pone otro que se cuenta de otra forma, no vale.
  const anterior = useRef<string | null | undefined>(undefined);
  const suya = mercancia ? mercancia.unidadSuplementaria : undefined;
  useEffect(() => {
    if (suya === undefined) return;
    if (anterior.current !== undefined && anterior.current !== suya) onForm((f) => (f.factorSuplementario ? { ...f, factorSuplementario: "" } : f));
    anterior.current = suya;
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [suya]);

  const unidad = form.unidad.trim() || "unidad";
  const calculado = mercancia?.factorCalculado ?? null;
  return (
    <>
      <CampoMercancia id="ar_nc" valor={form.codigoIntrastat} onCambio={(v) => onForm((f) => ({ ...f, codigoIntrastat: v }))} />
      {mercancia?.unidadSuplementaria && (
        <Campo etiqueta={`Unidades suplementarias (${mercancia.unidadSuplementaria} por ${unidad})`} id="ar_factor">
          <input id="ar_factor" className="num" inputMode="decimal" value={form.factorSuplementario} onChange={(e) => onForm((f) => ({ ...f, factorSuplementario: e.target.value }))} />
          {!form.factorSuplementario.trim() && (
            <p className="nota-campo" role="note">
              {calculado !== null ? `Sale de su unidad o de su peso: ${cantidad(calculado)} ${mercancia.unidadSuplementaria}.` : `Además de por kilos, se declara por ${(mercancia.nombreUnidad ?? mercancia.unidadSuplementaria).toLowerCase()}.`}
            </p>
          )}
        </Campo>
      )}
      <NotaMercancia mercancia={mercancia} />
    </>
  );
}

/** El de una familia: el que toman sus artículos nuevos. */
export function MercanciaFamilia({ valor, onCambio, children }: { valor: string; onCambio: (codigo: string) => void; children?: ReactNode }) {
  const mercancia = useMercancia(valor);
  return (
    <>
      <CampoMercancia id="fa_nc" valor={valor} onCambio={onCambio}>{children}</CampoMercancia>
      <NotaMercancia mercancia={mercancia} />
    </>
  );
}
