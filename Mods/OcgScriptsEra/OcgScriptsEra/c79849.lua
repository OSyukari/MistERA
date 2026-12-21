local s,id=GetID()
local M=Era.MC
function s.initial_effect(c)
	local e=M.effect(c,EFFECT_TYPE_ACTIVATE,EVENT_FREE_CHAIN,nil,nil,function(e,tp)
		local pool,n=M.standard,10
		if tp==(EraMasterPlayer or 0) then
			local options={aux.Stringid(id,0)}
			for _,group in ipairs({M.standard,M.service}) do
				for _,code in ipairs(group) do options[#options+1]=aux.Stringid(code,0) end
			end
			local choice=Duel.SelectOption(tp,table.unpack(options))
			if choice>0 then
				pool=M.standard[choice] or M.service[choice-#M.standard]
			end
		end
		M.create(1-tp,LOCATION_DECK,n,pool)
		Duel.Draw(1-tp,3,REASON_EFFECT)
		M.overflow(tp)
	end)
	e:SetCategory(CATEGORY_DRAW)
	e:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return Duel.IsPlayerCanDraw(1-tp,3) end
		Duel.SetOperationInfo(0,CATEGORY_DRAW,nil,0,1-tp,3)
	end)
	c:RegisterEffect(e)
end
