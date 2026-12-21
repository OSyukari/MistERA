-- MIA Vanguard
local s,id=GetID()
local mia=Era.MIA
function s.initial_effect(c)
	mia.deploy(c,id,function(e,tp)
		return Duel.GetFieldGroupCount(tp,LOCATION_MZONE,0)==0
			or Duel.GetFieldGroupCount(tp,0,LOCATION_MZONE)>0
	end,true)
	mia.onSummon(c,id+100000,function(tc)
		return mia.darkMachine(tc) and not tc:IsCode(id) and tc:IsAbleToHand()
	end)
	mia.recycle(c,id)
end
