-- Hot Springs Development Dept. Head Kasumi
local s,G=c6030,Era.Gehenna
function s.initial_effect(c)
	c:EnableReviveLimit()
	aux.AddXyzProcedure(c,aux.FilterBoolFunction(Card.IsRace,RACE_FIEND),6,2,s.material,aux.Stringid(6030,0),2,s.alternate)
	G.effect(c,1,EFFECT_TYPE_IGNITION,nil,LOCATION_MZONE,CATEGORY_DESTROY,nil,nil,G.backrowTarget,s.destroy,EFFECT_FLAG_CARD_TARGET)
	G.effect(c,2,EFFECT_TYPE_QUICK_O,EVENT_CHAINING,LOCATION_MZONE,CATEGORY_NEGATE+CATEGORY_DESTROY,
		s.condition,G.detach,s.target,s.negate,EFFECT_FLAG_DAMAGE_STEP+EFFECT_FLAG_DAMAGE_CAL)
end
function s.material(c)
	return c:IsFaceup() and c:IsRace(RACE_FIEND) and c:IsLevel(6)
end
function s.alternate(e,tp,chk)
	if chk==0 then return Duel.GetFlagEffect(tp,6030)==0 and Duel.IsExistingMatchingCard(G.spring,tp,LOCATION_SZONE,LOCATION_SZONE,1,nil) end
	Duel.RegisterFlagEffect(tp,6030,RESET_PHASE+PHASE_END,0,1)
end
function s.pop(tc,controller)
	if Duel.Destroy(tc,REASON_EFFECT)>0 then G.token(controller) end
end
function s.destroy(e,tp)
	local tc=Duel.GetFirstTarget()
	if tc:IsRelateToEffect(e) then s.pop(tc,tc:GetControler()) end
end
function s.condition(e,tp,eg,ep,ev,re)
	return re:IsActiveType(TYPE_SPELL+TYPE_TRAP) and Duel.IsChainNegatable(ev)
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return true end
	Duel.SetOperationInfo(0,CATEGORY_NEGATE,eg,1,0,0)
	if re:GetHandler():IsRelateToEffect(re) then Duel.SetOperationInfo(0,CATEGORY_DESTROY,eg,1,0,0) end
end
function s.negate(e,tp,eg,ep,ev,re)
	local tc=re:GetHandler()
	local controller=tc:GetControler()
	if Duel.NegateActivation(ev) and tc:IsRelateToEffect(re) then s.pop(tc,controller) end
end
