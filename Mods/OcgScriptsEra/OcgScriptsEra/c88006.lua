local s,id=GetID()
local X=Era.Eyes
function s.ally(tc) return tc:IsFaceup() and not tc:IsCode(id) and (tc:IsSetCard(SET_RELINQUISHED) or tc:IsSetCard(SET_MILLENNIUM_OCG)) end
function s.release(tc) return tc:IsRace(RACE_UNCONFIRMED) and tc:IsReleasable() end
function s.mill(tc) return not tc:IsCode(id) and tc:IsLevel(1) and tc:IsRace(X.magic) and tc:IsAbleToGrave() end
function s.equip(tc) return tc:GetEquipTarget() and tc:GetOriginalType()&TYPE_MONSTER~=0 and tc:IsAbleToRemove() end
function s.steal(tc) return tc:IsFaceup() and tc:IsType(TYPE_EFFECT) and tc:IsControlerCanBeChanged() end
function s.initial_effect(c)
	X.effect(c,EFFECT_TYPE_IGNITION,LOCATION_HAND,nil,0,function(e,tp)
		if c:IsRelateToEffect(e) and Duel.GetLocationCount(tp,LOCATION_MZONE)>0 then Duel.SpecialSummon(c,0,tp,tp,false,false,POS_FACEUP) end
	end,function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return Duel.IsExistingMatchingCard(s.ally,tp,LOCATION_MZONE,0,1,nil)
			and Duel.GetLocationCount(tp,LOCATION_MZONE)>0 and c:IsCanBeSpecialSummoned(e,0,tp,false,false) end
	end)
	X.effect(c,EFFECT_TYPE_IGNITION,LOCATION_MZONE,nil,1,function(e,tp)
		local tc=X.pick(tp,s.mill,LOCATION_DECK,0,HINTMSG_TOGRAVE)
		if tc then Duel.SendtoGrave(tc,REASON_EFFECT) end
	end,function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return Duel.IsExistingMatchingCard(s.mill,tp,LOCATION_DECK,0,1,nil) end
	end,nil,function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return Duel.IsExistingMatchingCard(s.release,tp,LOCATION_MZONE,0,1,nil) end
		Duel.Release(X.pick(tp,s.release,LOCATION_MZONE,0,HINTMSG_RELEASE),REASON_COST)
	end)
	X.effect(c,EFFECT_TYPE_IGNITION,LOCATION_GRAVE,nil,2,function(e,tp)
		local tc=Duel.GetFirstTarget()
		if not tc or not tc:IsRelateToEffect(e) then return end
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_REMOVE)
		local g=Duel.SelectMatchingCard(tp,s.equip,tp,LOCATION_SZONE,0,1,5,nil)
		if #g>0 and Duel.Remove(g,POS_FACEUP,REASON_EFFECT)>0 then Duel.GetControl(tc,tp,PHASE_END,1) end
	end,function(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
		if chkc then return chkc:IsControler(1-tp) and chkc:IsLocation(LOCATION_MZONE) and s.steal(chkc) end
		if chk==0 then return Duel.GetLocationCount(tp,LOCATION_MZONE)>0 and Duel.IsExistingMatchingCard(s.equip,tp,LOCATION_SZONE,0,1,nil)
			and Duel.IsExistingTarget(s.steal,tp,0,LOCATION_MZONE,1,nil) end
		Duel.SelectTarget(tp,s.steal,tp,0,LOCATION_MZONE,1,1,nil)
	end,nil,aux.bfgcost):SetProperty(EFFECT_FLAG_CARD_TARGET)
end
