-- MIA Follower
local s,id=GetID()
local mia=Era.MIA
function s.initial_effect(c)
	mia.deploy(c,id,function(e,tp)
		return Duel.IsExistingMatchingCard(s.other,tp,LOCATION_MZONE,0,1,nil)
	end,false)
	mia.onSummon(c,id+100000,function(tc)
		return tc:IsSetCard(SET_MIA) and tc:IsType(TYPE_SPELL+TYPE_TRAP) and tc:IsAbleToHand()
	end)
	mia.recycle(c,id)
end
function s.other(c)
	return c:IsFaceup() and c:IsSetCard(SET_MIA) and not c:IsCode(id)
end
