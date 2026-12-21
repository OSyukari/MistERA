local s,id,S=c79751,79751,Era.Slime
function s.initial_effect(c)
	local opts={own=LOCATION_ONFIELD+LOCATION_GRAVE,opp=LOCATION_SZONE,water=true,shuffle=true}
	local a=S.effect(c,0,EFFECT_TYPE_ACTIVATE,nil,EVENT_FREE_CHAIN,CATEGORY_SPECIAL_SUMMON+CATEGORY_FUSION_SUMMON,function(e,tp)
		S.fuse(e,tp,opts)
	end)
	a:SetCondition(function() return Duel.IsMainPhase() end)
	a:SetTarget(S.fusionTarget(opts))
	local b=S.effect(c,1,EFFECT_TYPE_IGNITION,LOCATION_GRAVE,nil,CATEGORY_SPECIAL_SUMMON+CATEGORY_TODECK,s.rebirth,id)
	b:SetCost(S.returnCost)
	b:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return Duel.IsExistingMatchingCard(s.higher,tp,LOCATION_GRAVE,0,1,nil,e,tp) end
		Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,LOCATION_EXTRA)
	end)
end
function s.lower(c,e,tp,level)
	return c:IsSetCard(SET_SLIME) and c:IsType(TYPE_FUSION) and c:GetLevel()<level and Duel.GetLocationCountFromEx(tp,tp,nil,c)>0
		and c:IsCanBeSpecialSummoned(e,SUMMON_TYPE_FUSION,tp,false,false)
end
function s.higher(c,e,tp)
	return c:IsSetCard(SET_SLIME) and c:IsType(TYPE_FUSION) and c:IsAbleToDeck()
		and Duel.IsExistingMatchingCard(s.lower,tp,LOCATION_EXTRA,0,1,nil,e,tp,c:GetLevel())
end
function s.rebirth(e,tp)
	local tc=S.choose(tp,aux.NecroValleyFilter(s.higher),LOCATION_GRAVE,0,HINTMSG_TODECK,e,tp)
	if not tc then return end
	local lv=tc:GetLevel()
	if Duel.SendtoDeck(tc,nil,SEQ_DECKSHUFFLE,REASON_EFFECT)==0 or not tc:IsLocation(LOCATION_EXTRA) then return end
	Duel.BreakEffect()
	local fc=S.choose(tp,s.lower,LOCATION_EXTRA,0,HINTMSG_SPSUMMON,e,tp,lv)
	if fc and Duel.SpecialSummon(fc,SUMMON_TYPE_FUSION,tp,tp,false,false,POS_FACEUP)>0 then fc:CompleteProcedure() end
end
