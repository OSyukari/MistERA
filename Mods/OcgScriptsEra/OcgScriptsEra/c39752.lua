local s,id,S=c39752,39752,Era.Slime
function s.initial_effect(c)
	local loc=LOCATION_DECK+LOCATION_GRAVE
	local a=S.effect(c,0,EFFECT_TYPE_IGNITION,LOCATION_MZONE,nil,CATEGORY_SPECIAL_SUMMON+CATEGORY_DAMAGE,function(e,tp)
		if Duel.GetLocationCount(tp,LOCATION_MZONE)<=0 then return end
		local tc=S.choose(tp,aux.NecroValleyFilter(S.small),loc,0,HINTMSG_SPSUMMON,e,tp)
		if tc and Duel.SpecialSummon(tc,0,tp,tp,false,false,POS_FACEUP)>0 then
			Duel.BreakEffect()
			Duel.Damage(tp,800,REASON_EFFECT)
		end
	end)
	a:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return Duel.GetLocationCount(tp,LOCATION_MZONE)>0 and Duel.IsExistingMatchingCard(S.small,tp,loc,0,1,nil,e,tp) end
		Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,loc)
		Duel.SetOperationInfo(0,CATEGORY_DAMAGE,nil,0,tp,800)
	end)
	local b=S.effect(c,1,EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O,nil,EVENT_TO_GRAVE,nil,function(e,tp)
		if Duel.GetFieldGroupCount(tp,0,LOCATION_DECK)<3 then return end
		local g=Duel.GetDecktopGroup(1-tp,3)
		Duel.ConfirmCards(tp,g)
		local valid=g:Filter(S.canPlace,nil)
		if #valid==0 then return end
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_FACEUP)
		local tc=valid:Select(tp,1,1,nil):GetFirst()
		-- Pulling a card out of the Deck normally schedules a full shuffle.
		Duel.DisableShuffleCheck()
		S.place(e,tp,tc,300,1-tp)
		Duel.DisableShuffleCheck(false)
	end)
	b:SetProperty(EFFECT_FLAG_DELAY)
	b:SetCondition(function() return c:IsPreviousLocation(LOCATION_ONFIELD) end)
	b:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return Duel.GetFieldGroupCount(tp,0,LOCATION_DECK)>=3 and Duel.GetLocationCount(1-tp,LOCATION_SZONE)>0 end
	end)
end
