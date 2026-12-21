local s,id,S=c59751,59751,Era.Slime
function s.initial_effect(c)
	S.fusion(c)
	local e=S.effect(c,1,EFFECT_TYPE_IGNITION,LOCATION_MZONE,nil,CATEGORY_TOGRAVE,function(e,tp)
		if not S.sendOpponent(tp) then return end
		local function female(tc) return tc:IsFaceup() and S.canPlace(tc) end
		if Duel.IsExistingMatchingCard(female,tp,0,LOCATION_MZONE,1,nil) and Duel.SelectYesNo(tp,aux.Stringid(id,2)) then
			Duel.BreakEffect()
			S.place(e,tp,S.choose(tp,female,0,LOCATION_MZONE),500)
		end
	end)
	e:SetTarget(S.sendTarget)
end
