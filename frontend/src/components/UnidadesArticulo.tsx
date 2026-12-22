import { useEffect, useRef, useState } from "react";
import { Campo } from "./Ficha";
import { SelectorUnidad } from "./SelectorUnidad";
import { numeroDeTexto } from "../lib/tabla";
import { cantidadCon, mismaUnidad, type UnidadMedida } from "../lib/unidades";
import { dun14, nombreTipoCodigo, revisarCodigo } from "../lib/codigosBarras";
import { cambiarUnidad, factoresUnidades, nuevaClave, pesosUnidades, quitarUnidad, volumenDeMedidas, volumenesUnidades, type FilaCodigo, type FormularioArticulo } from "../lib/articulos";

interface Props {
  form: FormularioArticulo;
  onForm: (cambio: (f: FormularioArticulo) => FormularioArticulo) => void;
  /** Unidades del maestro (vacía mientras se leen). */
  unidades: UnidadMedida[];
  /** Unidad base guardada, para avisar de lo que no se convierte al cambiarla; sin ella, es un alta. */
  baseGuardada?: string;
}

/**
 * Unidades del artículo: la base (en la que se cuentan el stock y los precios) y los envases y demás unidades en las que
 * se compra, se vende o se transporta, cada una con lo que contiene. Debajo, sus códigos de barras: cada unidad lleva el suyo.
 */
export function UnidadesArticulo({ form, onForm, unidades, baseGuardada }: Props) {
  const base = form.unidad || "ud";
  const esServicio = form.clase === "Servicio";
  const factores = factoresUnidades(form);
  const pesos = pesosUnidades(form);
  const volumenes = volumenesUnidades(form);
  const usadas = [base, ...form.unidades.map((u) => u.unidad)].filter(Boolean);
  const set = (cambio: Partial<FormularioArticulo>) => onForm((f) => ({ ...f, ...cambio }));
  const conPeso = !esServicio;

  /** Al elegir la unidad de una fila vacía se propone lo que contiene, si las dos miden lo mismo (1 t = 1000 kg). */
  function elegir(clave: string, unidad: string) {
    onForm((f) => {
      const nuevo = cambiarUnidad(f, clave, unidad);
      const fila = nuevo.unidades.find((u) => u.clave === clave);
      if (!fila || fila.cantidad.trim() || fila.en) return nuevo;
      const una = unidades.find((u) => mismaUnidad(u.codigo, unidad));
      const suBase = unidades.find((u) => mismaUnidad(u.codigo, f.unidad));
      if (!una?.equivalencia || !suBase?.equivalencia || una.magnitud !== suBase.magnitud) return nuevo;
      const propuesta = String(Math.round((una.equivalencia / suBase.equivalencia) * 1e6) / 1e6).replace(".", ",");
      return { ...nuevo, unidades: nuevo.unidades.map((u) => (u.clave === clave ? { ...u, cantidad: propuesta } : u)) };
    });
  }
  const cambiar = (clave: string, cambio: Partial<{ cantidad: string; en: string; tara: string; volumen: string }>) =>
    onForm((f) => ({ ...f, unidades: f.unidades.map((u) => (u.clave === clave ? { ...u, ...cambio } : u)) }));

  const esCompra = (unidad: string) => (form.unidadCompra ? mismaUnidad(form.unidadCompra, unidad) : mismaUnidad(unidad, base));
  const esVenta = (unidad: string) => (form.unidadVenta ? mismaUnidad(form.unidadVenta, unidad) : mismaUnidad(unidad, base));
  // Si no se dice otra cosa se transporta en lo que se vende, y si cambia la venta, el bulto va con ella.
  const esBulto = (unidad: string) => (form.unidadBulto ? mismaUnidad(form.unidadBulto, unidad) : esVenta(unidad));
  const ponerBulto = (unidad: string) => set({ unidadBulto: esVenta(unidad) ? "" : unidad });

  return (
    <>
      <div className="rejilla">
        <h3 className="seccion-ficha">Unidades</h3>
        <Campo etiqueta="Unidad base" id="ar_unidad">
          <SelectorUnidad id="ar_unidad" valor={form.unidad} unidades={unidades} excluir={form.unidades.map((u) => u.unidad)} onCambio={(unidad) => onForm((f) => ({ ...f, unidad, unidadBulto: f.unidadBulto && mismaUnidad(f.unidadBulto, f.unidad) ? unidad : f.unidadBulto }))} />
        </Campo>
        <p className="nota-campo nota-lado">En ella se cuentan el stock y los precios de la ficha.</p>
        {baseGuardada && !mismaUnidad(baseGuardada, form.unidad) && (
          <p className="nota-campo nota-fila" role="status">
            Al cambiar «{baseGuardada}» por «{base}» no se convierten las existencias, los precios ni los documentos ya hechos: revísalos después de guardar.
          </p>
        )}
      </div>
      {form.unidades.length === 0 ? (
        <p className="vacio-ficha">Se compra y se vende por {base}. Añade la caja, el palé o cualquier otra unidad en la que se maneje.</p>
      ) : (
        <div className="tabla-desplazable">
          <table className="tabla-ficha tabla-flota tabla-unidades" aria-label="Unidades del artículo">
            <thead>
              <tr>
                <th>Unidad</th>
                <th className="num">Contiene</th>
                <th>De</th>
                <th className="num">Equivale a</th>
                {conPeso && <th className="num">Tara (kg)</th>}
                {conPeso && <th className="num">Bruto (kg)</th>}
                {conPeso && <th className="num">Volumen (dm³)</th>}
                <th className="col-marca">Compra</th>
                <th className="col-marca">Venta</th>
                {conPeso && <th className="col-marca">Bulto</th>}
                <th />
              </tr>
            </thead>
            <tbody>
              <tr>
                <td data-titulo="Unidad">{base}</td>
                <td />
                <td />
                <td className="num" data-titulo="Equivale a">unidad base</td>
                {conPeso && <td />}
                {conPeso && <td className="num" data-titulo="Peso bruto (kg)">{peso(numeroDeTexto(form.pesoBruto) ?? numeroDeTexto(form.pesoNeto))}</td>}
                {conPeso && <td className="num" data-titulo="Volumen (dm³)">{peso(numeroDeTexto(form.volumen) ?? volumenDeMedidas(form))}</td>}
                <td className="col-marca" data-titulo="Compra">
                  <input type="radio" name="ar_ucompra" aria-label={`Se compra por ${base}`} checked={esCompra(base)} onChange={() => set({ unidadCompra: "" })} />
                </td>
                <td className="col-marca" data-titulo="Venta">
                  <input type="radio" name="ar_uventa" aria-label={`Se vende por ${base}`} checked={esVenta(base)} onChange={() => set({ unidadVenta: "" })} />
                </td>
                {conPeso && (
                  <td className="col-marca" data-titulo="Bulto">
                    <input type="radio" name="ar_ubulto" aria-label={`Se transporta por ${base}`} checked={esBulto(base)} onChange={() => ponerBulto(base)} />
                  </td>
                )}
                <td />
              </tr>
              {form.unidades.map((u, i) => {
                const factor = factores.get(u.clave) ?? null;
                const nombre = u.unidad || `la unidad ${i + 1}`;
                return (
                  <tr key={u.clave}>
                    <td data-titulo="Unidad">
                      <SelectorUnidad id={`ar_u_${i}`} etiqueta={`Unidad ${i + 1}`} valor={u.unidad} unidades={unidades} excluir={usadas} onCambio={(v) => elegir(u.clave, v)} />
                    </td>
                    <td className="num" data-titulo="Contiene">
                      <input className="num" inputMode="decimal" size={7} aria-label={`Cuánto contiene ${nombre}`} value={u.cantidad} onChange={(e) => cambiar(u.clave, { cantidad: e.target.value })} />
                    </td>
                    <td data-titulo="De">
                      <select aria-label={`En qué se cuenta ${nombre}`} value={u.en} onChange={(e) => cambiar(u.clave, { en: e.target.value })}>
                        <option value="">{base}</option>
                        {form.unidades.filter((x) => x.clave !== u.clave && x.unidad).map((x) => (
                          <option key={x.clave} value={x.unidad}>{x.unidad}</option>
                        ))}
                      </select>
                    </td>
                    <td className="num" data-titulo="Equivale a">{factor === null ? "—" : cantidadCon(factor, base)}</td>
                    {conPeso && (
                      <td className="num" data-titulo="Tara (kg)">
                        <input className="num" inputMode="decimal" size={6} aria-label={`Tara de ${nombre} en kg`} value={u.tara} onChange={(e) => cambiar(u.clave, { tara: e.target.value })} />
                      </td>
                    )}
                    {conPeso && <td className="num" data-titulo="Peso bruto (kg)">{peso(pesos.get(u.clave) ?? null)}</td>}
                    {conPeso && (
                      <td className="num" data-titulo="Volumen (dm³)">
                        <div>
                          <input className="num" inputMode="decimal" size={6} aria-label={`Volumen de ${nombre} en dm³`} value={u.volumen} onChange={(e) => cambiar(u.clave, { volumen: e.target.value })} />
                          {!u.volumen.trim() && volumenes.get(u.clave) != null && <span className="nota-campo">Lo que contiene: {peso(volumenes.get(u.clave) ?? null)}</span>}
                        </div>
                      </td>
                    )}
                    <td className="col-marca" data-titulo="Compra">
                      <input type="radio" name="ar_ucompra" aria-label={`Se compra por ${nombre}`} disabled={!u.unidad} checked={u.unidad !== "" && esCompra(u.unidad)} onChange={() => set({ unidadCompra: u.unidad })} />
                    </td>
                    <td className="col-marca" data-titulo="Venta">
                      <input type="radio" name="ar_uventa" aria-label={`Se vende por ${nombre}`} disabled={!u.unidad} checked={u.unidad !== "" && esVenta(u.unidad)} onChange={() => set({ unidadVenta: u.unidad })} />
                    </td>
                    {conPeso && (
                      <td className="col-marca" data-titulo="Bulto">
                        <input type="radio" name="ar_ubulto" aria-label={`Se transporta por ${nombre}`} disabled={!u.unidad} checked={u.unidad !== "" && esBulto(u.unidad)} onChange={() => ponerBulto(u.unidad)} />
                      </td>
                    )}
                    <td className="acciones-fila">
                      <button type="button" className="btn small ghost" aria-label={`Quitar ${nombre}`} onClick={() => onForm((f) => quitarUnidad(f, u.clave))}>Quitar</button>
                    </td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
      )}
      <div className="pie-lista">
        <button type="button" className="btn small secondary"
          onClick={() => onForm((f) => ({ ...f, unidades: [...f.unidades, { clave: nuevaClave(), unidad: "", cantidad: "", en: "", tara: "", volumen: "" }] }))}>
          + Añadir unidad
        </button>
      </div>
      <CodigosArticulo form={form} onForm={onForm} unidades={unidades} />
    </>
  );
}

const peso = (n: number | null) => (n === null ? "—" : n.toLocaleString("es-ES", { maximumFractionDigits: 3 }));

/** Códigos de barras del artículo: el de la unidad base y el de cada envase, con su tipo y su dígito de control revisado. */
function CodigosArticulo({ form, onForm, unidades }: Pick<Props, "form" | "onForm" | "unidades">) {
  const base = form.unidad || "ud";
  const filas = form.codigosBarras;
  const campos = useRef<Record<string, HTMLInputElement | null>>({});
  // Fila recién añadida, para poner en ella el cursor (y seguir leyendo con el lector).
  const [enfocar, setEnfocar] = useState<string | null>(null);
  useEffect(() => {
    if (!enfocar) return;
    campos.current[enfocar]?.focus();
    setEnfocar(null);
  }, [enfocar]);

  const cambiar = (clave: string, cambio: Partial<FilaCodigo>) =>
    onForm((f) => ({ ...f, codigosBarras: f.codigosBarras.map((c) => (c.clave === clave ? { ...c, ...cambio } : cambio.principal ? { ...c, principal: false } : c)) }));
  function anadir(nuevos: Partial<FilaCodigo>[]) {
    const creados = nuevos.map((n) => ({ clave: nuevaClave(), codigo: "", unidad: "", principal: false, interno: false, ...n }));
    onForm((f) => {
      const lista = [...f.codigosBarras, ...creados];
      return { ...f, codigosBarras: lista.some((c) => c.principal) ? lista : lista.map((c, i) => ({ ...c, principal: i === 0 })) };
    });
    return creados[creados.length - 1]?.clave;
  }
  function quitar(clave: string) {
    onForm((f) => {
      const lista = f.codigosBarras.filter((c) => c.clave !== clave);
      return { ...f, codigosBarras: lista.some((c) => c.principal) ? lista : lista.map((c, i) => ({ ...c, principal: i === 0 })) };
    });
  }
  // El lector de códigos termina con Intro: pasa al código siguiente, o abre una fila nueva si era el último.
  function siguiente(i: number) {
    if (!filas[i].codigo.trim()) return;
    if (i < filas.length - 1) campos.current[filas[i + 1].clave]?.focus();
    else setEnfocar(anadir([{}]) ?? null);
  }

  // Envases sin código, para los que se puede proponer el DUN-14 a partir del EAN de la unidad base.
  const deLaBase = filas.find((c) => !c.interno && (!c.unidad || mismaUnidad(c.unidad, base)) && dun14(c.codigo, 1) !== null);
  const sinCodigo = form.unidades.filter((u) => u.unidad && unidades.some((x) => x.magnitud === "Envase" && mismaUnidad(x.codigo, u.unidad)) && !filas.some((c) => mismaUnidad(c.unidad, u.unidad)));
  function proponerDun() {
    if (!deLaBase) return;
    const usados = new Set(filas.map((c) => c.codigo.trim()));
    const nuevos: Partial<FilaCodigo>[] = [];
    for (const u of sinCodigo) {
      for (let indicador = 1; indicador <= 8; indicador++) {
        const codigo = dun14(deLaBase.codigo, indicador);
        if (!codigo || usados.has(codigo)) continue;
        usados.add(codigo);
        nuevos.push({ codigo, unidad: u.unidad });
        break;
      }
    }
    if (nuevos.length > 0) anadir(nuevos);
  }

  return (
    <>
      <h3 className="seccion-ficha">Códigos de barras</h3>
      {filas.length === 0 ? (
        <p className="vacio-ficha">Sin códigos de barras. Cada unidad puede llevar el suyo: el EAN en {base} y el DUN-14 en la caja o el palé.</p>
      ) : (
        <div className="tabla-desplazable">
          <table className="tabla-ficha tabla-unidades" aria-label="Códigos de barras del artículo">
            <thead>
              <tr>
                <th>Código</th>
                <th>Tipo</th>
                <th>Unidad que lo lleva</th>
                <th className="col-marca">Principal</th>
                <th />
              </tr>
            </thead>
            <tbody>
              {filas.map((c, i) => {
                const { tipo, correcto } = revisarCodigo(c.codigo);
                const mal = correcto !== undefined && !c.interno;
                return (
                  <tr key={c.clave}>
                    <td>
                      <input ref={(n) => { campos.current[c.clave] = n; }} className="mono" maxLength={40} size={18} aria-label={`Código de barras ${i + 1}`} aria-invalid={mal || undefined}
                        aria-describedby={mal ? `ar_cb_${i}` : undefined} value={c.codigo} onChange={(e) => cambiar(c.clave, { codigo: e.target.value })}
                        onKeyDown={(e) => {
                          if (e.key !== "Enter") return;
                          e.preventDefault();
                          siguiente(i);
                        }} />
                      {mal && (
                        <p className="ayuda-error" id={`ar_cb_${i}`}>
                          El dígito de control no cuadra: sería {correcto}.{" "}
                          <button type="button" className="btn small ghost" onClick={() => cambiar(c.clave, { codigo: correcto })}>Corregir</button>
                        </p>
                      )}
                    </td>
                    <td className="col-tipo-codigo" data-titulo="Tipo">
                      {tipo === "Interno" ? (
                        c.codigo.trim() ? "Interno" : "—"
                      ) : (
                        <select aria-label={`Tipo del código ${i + 1}`} value={c.interno ? "Interno" : tipo} onChange={(e) => cambiar(c.clave, { interno: e.target.value === "Interno" })}>
                          <option value={tipo}>{nombreTipoCodigo(tipo)}</option>
                          <option value="Interno">Interno</option>
                        </select>
                      )}
                    </td>
                    <td data-titulo="Unidad que lo lleva">
                      <select aria-label={`Unidad del código ${i + 1}`} value={c.unidad} onChange={(e) => cambiar(c.clave, { unidad: e.target.value })}>
                        <option value="">{base}</option>
                        {form.unidades.filter((u) => u.unidad).map((u) => (
                          <option key={u.clave} value={u.unidad}>{u.unidad}</option>
                        ))}
                      </select>
                    </td>
                    <td className="col-marca" data-titulo="Principal">
                      <input type="radio" name="ar_cprincipal" aria-label={`Código ${i + 1} principal`} checked={c.principal} onChange={() => cambiar(c.clave, { principal: true })} />
                    </td>
                    <td className="acciones-fila">
                      <button type="button" className="btn small ghost" aria-label={`Quitar el código ${i + 1}`} onClick={() => quitar(c.clave)}>Quitar</button>
                    </td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
      )}
      <div className="pie-lista">
        <button type="button" className="btn small secondary" onClick={() => setEnfocar(anadir([{}]) ?? null)}>+ Añadir código</button>
        {deLaBase && sinCodigo.length > 0 && (
          <button type="button" className="btn small secondary" onClick={proponerDun}>Proponer DUN-14 de {sinCodigo.map((u) => u.unidad).join(" y ")}</button>
        )}
      </div>
    </>
  );
}
