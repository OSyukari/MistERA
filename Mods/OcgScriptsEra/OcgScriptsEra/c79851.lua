local s,id=GetID()
local M=Era.MC
function s.initial_effect(c)
	local e=M.effect(c,EFFECT_TYPE_ACTIVATE,EVENT_FREE_CHAIN,nil,id,function(e,tp)
		if not s.space(tp) then return end
		local tc=Duel.CreateToken(tp,179851)
		if Duel.SpecialSummon(tc,0,tp,tp,false,false,POS_FACEUP_DEFENSE)==0 then return end
		for _,code in ipairs({EFFECT_CANNOT_BE_FUSION_MATERIAL,EFFECT_CANNOT_BE_SYNCHRO_MATERIAL,
			EFFECT_CANNOT_BE_XYZ_MATERIAL,EFFECT_CANNOT_BE_LINK_MATERIAL,EFFECT_CANNOT_BE_RITUAL_MATERIAL}) do
			local d=Effect.CreateEffect(c)
			d:SetType(EFFECT_TYPE_SINGLE)
			d:SetCode(code)
			d:SetProperty(EFFECT_FLAG_CANNOT_DISABLE+EFFECT_FLAG_UNCOPYABLE)
			d:SetValue(1)
			d:SetReset(RESET_EVENT+RESETS_STANDARD)
			tc:RegisterEffect(d)
		end
		if not Duel.IsExistingMatchingCard(M.normal,tp,0,LOCATION_GRAVE,1,nil) or not Duel.SelectYesNo(tp,210) then return end
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SELECT)
		local card=Duel.SelectMatchingCard(tp,M.normal,tp,0,LOCATION_GRAVE,1,1,nil):GetFirst()
		if not card then return end
		M.create(1-tp,LOCATION_DECK,2,card:GetOriginalCode())
		Duel.Draw(1-tp,1,REASON_EFFECT)
	end)
	e:SetCategory(CATEGORY_SPECIAL_SUMMON+CATEGORY_TOKEN)
	e:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return s.space(tp) end
		Duel.SetOperationInfo(0,CATEGORY_TOKEN,nil,1,0,0)
		Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,0)
	end)
	c:RegisterEffect(e)
	M.recoverScale(c,id)
end
function s.space(tp)
	return Duel.GetLocationCount(tp,LOCATION_MZONE)>0 and
		Duel.IsPlayerCanSpecialSummonMonster(tp,179851,SET_MC,TYPE_TOKEN+TYPE_NORMAL+TYPE_MONSTER,0,100,1,RACE_MACHINE,ATTRIBUTE_LIGHT)
end
