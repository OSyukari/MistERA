local s,id,T=c59932,59932,Era.Tentacle
function s.initial_effect(c)
	T.contact(c,3)
	T.effect(c,2,EFFECT_TYPE_QUICK_O,EVENT_CHAINING,LOCATION_MZONE,s.negate,nil,T.negatable,T.pay)
end
function s.negate(e,tp,eg,ep,ev,re)
	if Duel.NegateEffect(ev) and re:GetHandler():IsRelateToEffect(re) then Duel.Destroy(re:GetHandler(),REASON_EFFECT) end
end
