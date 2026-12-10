import { useEffect, useRef, useState } from 'react'

interface TooltipState {
  text: string
  x: number
  y: number
  placement: 'top' | 'bottom'
}

const HOVER_DELAY_MS = 2000

/**
 * Exibe automaticamente um card explicativo dark ao manter o mouse por mais de 2 segundos
 * sobre qualquer controle com atributo data-help, mantendo posicionamento dentro da tela.
 */
export function GlobalHelpTooltip() {
  const [tip, setTip] = useState<TooltipState | null>(null)
  const timerRef = useRef<ReturnType<typeof setTimeout> | null>(null)
  const activeElRef = useRef<HTMLElement | null>(null)

  useEffect(() => {
    const clearTimer = () => {
      if (timerRef.current !== null) {
        clearTimeout(timerRef.current)
        timerRef.current = null
      }
    }

    const hideAll = () => {
      clearTimer()
      activeElRef.current = null
      setTip(null)
    }

    const scheduleForElement = (el: HTMLElement) => {
      const text = el.getAttribute('data-help')?.trim()
      if (!text) return
      clearTimer()
      activeElRef.current = el
      setTip(null)

      timerRef.current = setTimeout(() => {
        if (activeElRef.current !== el || !document.body.contains(el)) return
        const latestText = el.getAttribute('data-help')?.trim()
        if (!latestText) return
        const rect = el.getBoundingClientRect()
        const centerX = rect.left + rect.width / 2
        const clampedX = Math.max(150, Math.min(window.innerWidth - 150, centerX))
        const preferTop = rect.top > 92
        setTip({
          text: latestText,
          x: clampedX,
          y: preferTop ? rect.top - 10 : rect.bottom + 10,
          placement: preferTop ? 'top' : 'bottom',
        })
      }, HOVER_DELAY_MS)
    }

    const onPointerOver = (e: PointerEvent) => {
      const target = e.target instanceof Element ? e.target.closest('[data-help]') : null
      if (!(target instanceof HTMLElement)) {
        if (activeElRef.current) hideAll()
        return
      }
      if (target === activeElRef.current) return
      scheduleForElement(target)
    }

    const onPointerOut = (e: PointerEvent) => {
      const cur = activeElRef.current
      if (!cur) return
      const related = e.relatedTarget instanceof Element ? e.relatedTarget.closest('[data-help]') : null
      if (related === cur) return
      if (related instanceof HTMLElement) {
        scheduleForElement(related)
      } else {
        hideAll()
      }
    }

    window.addEventListener('pointerover', onPointerOver, true)
    window.addEventListener('pointerout', onPointerOut, true)
    window.addEventListener('pointerdown', hideAll, true)
    window.addEventListener('scroll', hideAll, true)
    window.addEventListener('keydown', hideAll, true)
    window.addEventListener('blur', hideAll)

    return () => {
      clearTimer()
      window.removeEventListener('pointerover', onPointerOver, true)
      window.removeEventListener('pointerout', onPointerOut, true)
      window.removeEventListener('pointerdown', hideAll, true)
      window.removeEventListener('scroll', hideAll, true)
      window.removeEventListener('keydown', hideAll, true)
      window.removeEventListener('blur', hideAll)
    }
  }, [])

  if (!tip) return null

  return (
    <div
      role="tooltip"
      style={{
        left: `${tip.x}px`,
        top: `${tip.y}px`,
        transform: tip.placement === 'top' ? 'translate(-50%, -100%)' : 'translate(-50%, 0)',
      }}
      className="pointer-events-none fixed z-[10000] max-w-[280px] rounded-xl border border-white/15 bg-neutral-950/95 px-3 py-2 text-[11px] leading-relaxed text-neutral-200 shadow-2xl shadow-black/90 backdrop-blur-xl borda-neon animate-in fade-in-0 zoom-in-95 duration-150"
    >
      {tip.text}
    </div>
  )
}
