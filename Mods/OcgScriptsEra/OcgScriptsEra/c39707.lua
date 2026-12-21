local s,id,T=c39707,39707,Era.Tentacle
function s.initial_effect(c)
	T.summon(c,1,s.set,s.canSet)
	local e=Effect.CreateEffect(c)
	e:SetType(EFFECT_TYPE_QUICK_O)
	e:SetRange(LOCATION_MZONE)
	e:SetCode(EVENT_FREE_CHAIN)
	e:SetProperty(EFFECT_FLAG_CARD_TARGET)
	e:SetCategory(CATEGORY_CONTROL+CATEGORY_TOGRAVE)
	e:SetCountLimit(1,id+100000)
	e:SetTarget(s.target)
	e:SetOperation(s.take)
	c:RegisterEffect(e)
	T.effect(c,3,EFFECT_TYPE_IGNITION,nil,LOCATION_GRAVE,s.recover,s.canRecover)
end
function s.settable(c) return T.card(c) and c:IsType(TYPE_TRAP+TYPE_QUICKPLAY) and c:IsSSetable() end
function s.canSet(e,tp)
	return Duel.GetLocationCount(tp,LOCATION_SZONE)>0 and Duel.IsExistingMatchingCard(s.settable,tp,LOCATION_DECK,0,1,nil)
end
function s.set(e,tp)
	if not s.canSet(e,tp) then return end
	local tc=T.select(tp,HINTMSG_SET,s.settable,LOCATION_DECK,0,1,1,nil):GetFirst()
	if tc and Duel.SSet(tp,tc)>0 then
		T.apply(e:GetHandler(),tc,tc:IsType(TYPE_TRAP) and EFFECT_TRAP_ACT_IN_SET_TURN or EFFECT_QP_ACT_IN_SET_TURN,nil,T.turn)
	end
end
function s.victim(c) return Era.FemaleFilter(c) and c:IsControlerCanBeChanged() end
function s.send(c,tp) return c:IsAbleToGrave() and (Duel.GetLocationCount(tp,LOCATION_MZONE)>0 or c:IsLocation(LOCATION_MZONE)) end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
	if chkc then return chkc:IsControler(1-tp) and chkc:IsLocation(LOCATION_MZONE) and s.victim(chkc) end
	if chk==0 then return Duel.IsExistingTarget(s.victim,tp,0,LOCATION_MZONE,1,nil)
		and Duel.IsExistingMatchingCard(s.send,tp,LOCATION_HAND+LOCATION_ONFIELD,0,1,nil,tp) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_CONTROL)
	local g=Duel.SelectTarget(tp,s.victim,tp,0,LOCATION_MZONE,1,1,nil)
	Duel.SetOperationInfo(0,CATEGORY_CONTROL,g,1,0,0)
end
function s.take(e,tp)
	local tc=Duel.GetFirstTarget()
	local g=T.select(tp,HINTMSG_TOGRAVE,s.send,LOCATION_HAND+LOCATION_ONFIELD,0,1,1,nil,tp)
	if #g>0 and Duel.SendtoGrave(g,REASON_EFFECT)>0 and tc and tc:IsRelateToEffect(e) and Duel.GetControl(tc,tp,PHASE_END,1) then
		Era.Trigger(e:GetHandler(),"evil_eye",tc,50)
	end
end
function s.spell(c) return T.card(c) and c:IsType(TYPE_SPELL+TYPE_TRAP) and c:IsAbleToHand() end
function s.canRecover(e,tp)
	return e:GetHandler():IsAbleToDeck() and Duel.IsExistingMatchingCard(s.spell,tp,LOCATION_GRAVE,0,1,nil)
end
function s.recover(e,tp)
	local c=e:GetHandler()
	local g=T.select(tp,HINTMSG_ATOHAND,s.spell,LOCATION_GRAVE,0,1,1,nil)
	if #g>0 and Duel.SendtoHand(g,nil,REASON_EFFECT)>0 then
		Duel.ConfirmCards(1-tp,g)
		if c:IsRelateToEffect(e) then Duel.SendtoDeck(c,nil,SEQ_DECKSHUFFLE,REASON_EFFECT) end
	end
end
