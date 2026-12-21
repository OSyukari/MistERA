local s,id=GetID()
local X=Era.Eyes
function s.set(tc) return tc:IsCode(88010) and tc:IsSSetable() end
function s.victim(tc) return X.femaleEquip(tc) and tc:IsType(TYPE_EFFECT) end
function s.cost(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return e:GetHandler():IsDiscardable() end
	Duel.SendtoGrave(e:GetHandler(),REASON_COST+REASON_DISCARD)
end
function s.initial_effect(c)
	X.effect(c,EFFECT_TYPE_IGNITION,LOCATION_HAND,nil,0,function(e,tp)
		if Duel.GetLocationCount(tp,LOCATION_SZONE)<=0 then return end
		local tc=X.pick(tp,s.set,LOCATION_HAND+LOCATION_DECK,0,HINTMSG_SET)
		if tc then Duel.SSet(tp,tc) end
	end,function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return Duel.GetLocationCount(tp,LOCATION_SZONE)>0 and Duel.IsExistingMatchingCard(s.set,tp,LOCATION_HAND+LOCATION_DECK,0,1,nil) end
	end,nil,s.cost)
	X.effect(c,EFFECT_TYPE_IGNITION,LOCATION_HAND,nil,1,function(e,tp)
		local tc=Duel.GetFirstTarget()
		if not tc or not tc:IsRelateToEffect(e) then return end
		X.attach(tp,tc,X.pick(tp,X.face,LOCATION_MZONE,0,HINTMSG_EQUIP,88005),true)
	end,function(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
		if chkc then return chkc:IsControler(1-tp) and chkc:IsLocation(LOCATION_GRAVE) and s.victim(chkc) end
		if chk==0 then return X.has(tp,88005) and Duel.GetLocationCount(tp,LOCATION_SZONE)>0 and Duel.IsExistingTarget(s.victim,tp,0,LOCATION_GRAVE,1,nil) end
		Duel.SelectTarget(tp,s.victim,tp,0,LOCATION_GRAVE,1,1,nil)
	end,nil,s.cost):SetProperty(EFFECT_FLAG_CARD_TARGET)
	X.battle(c,false)
end
