local s,id=GetID()
local X=Era.Eyes
function s.magic(tc) return tc:IsFaceup() and tc:IsRace(X.magic) end
function s.gift(tc,e,tp) return X.female(tc) and tc:IsCanBeSpecialSummoned(e,0,tp,false,false,POS_FACEUP_ATTACK,1-tp) end
function s.initial_effect(c)
	X.effect(c,EFFECT_TYPE_IGNITION,LOCATION_HAND+LOCATION_GRAVE,nil,0,function(e,tp)
		if c:IsRelateToEffect(e) and Duel.GetLocationCount(tp,LOCATION_MZONE)>0 then Duel.SpecialSummon(c,0,tp,tp,false,false,POS_FACEUP) end
	end,function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return Duel.GetLocationCount(tp,LOCATION_MZONE)>0 and c:IsCanBeSpecialSummoned(e,0,tp,false,false)
			and Duel.IsExistingMatchingCard(s.magic,tp,LOCATION_MZONE,LOCATION_MZONE,1,nil) end
	end)
	X.effect(c,EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_F,nil,EVENT_SPSUMMON_SUCCESS,1,function(e,tp)
		if Duel.GetLocationCount(1-tp,LOCATION_MZONE)>0 then
			local tc=X.pick(tp,s.gift,0,LOCATION_DECK,HINTMSG_SPSUMMON,e,tp)
			if tc and Duel.SpecialSummon(tc,0,tp,1-tp,false,false,POS_FACEUP_ATTACK)>0 then return end
		end
		Duel.DiscardHand(tp,nil,1,1,REASON_EFFECT+REASON_DISCARD)
	end)
	local bind=X.effect(c,EFFECT_TYPE_QUICK_O,LOCATION_MZONE,EVENT_FREE_CHAIN,2,function(e,tp)
		local tc=Duel.GetFirstTarget()
		if not tc or not tc:IsRelateToEffect(e) or not X.active(e) or not X.bind(tp,c,tc) then return end
		local own=X.pick(tp,Card.IsType,LOCATION_MZONE,0,HINTMSG_DESTROY,TYPE_MONSTER)
		if own then Duel.Destroy(own,REASON_EFFECT) end
	end,function(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
		if chkc then return chkc:IsLocation(LOCATION_MZONE) and chkc:IsControler(1-tp) and Era.FemaleFilter(chkc) end
		if chk==0 then return Duel.GetLocationCount(tp,LOCATION_SZONE)>0 and Duel.IsExistingTarget(Era.FemaleFilter,tp,0,LOCATION_MZONE,1,nil) end
		Duel.SelectTarget(tp,Era.FemaleFilter,tp,0,LOCATION_MZONE,1,1,nil)
	end,function() return Duel.IsMainPhase() end)
	bind:SetProperty(EFFECT_FLAG_CARD_TARGET)
	X.boundEnd(c)
end
